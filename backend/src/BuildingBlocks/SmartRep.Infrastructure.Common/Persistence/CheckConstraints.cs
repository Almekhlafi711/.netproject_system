using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace SmartRep.Infrastructure.Common.Persistence;

/// <summary>
/// قيود CHECK في القاعدة نفسها: خط الدفاع الأخير لصحة البيانات. قواعد العمل تُفرض أولاً في طبقة النطاق والتحقق
/// (FluentValidation) برسائل عربية واضحة، وهذه القيود تضمن ألا تدخل القاعدةَ قيمةٌ مستحيلة (كمية سالبة، نسبة فوق
/// 100%، نهاية قبل البداية، حالة غير معروفة) حتى من سكربت يدوي أو تكامل خارجي أو خطأ برمجي مستقبلي.
/// الاسم موحد: CK_{الجدول}_{الوصف}.
/// </summary>
public static class CheckConstraints
{
    /// <summary>يضيف قيد CHECK للجدول باسم CK_{الجدول}_{name}. الشرط بصيغة SQL Server والأعمدة بين أقواس مربعة.</summary>
    public static EntityTypeBuilder<TEntity> HasCheck<TEntity>(this EntityTypeBuilder<TEntity> builder, string name, string condition)
        where TEntity : class
    {
        var table = builder.Metadata.GetTableName()
            ?? throw new InvalidOperationException($"حدد اسم جدول {typeof(TEntity).Name} (ToTable) قبل إضافة قيود CHECK.");
        builder.Metadata.AddCheckConstraint($"CK_{table}_{name}", condition);
        return builder;
    }

    /// <summary>
    /// قيد CHECK آلي لكل عمود تعداد (enum) مخزَّن نصاً: لا تقبل القاعدة إلا أسماء قيم التعداد. القائمة تُولَّد من
    /// التعداد نفسه، فإضافة قيمة جديدة في الكود تظهر تلقائياً في الـ Migration التالية. تُستثنى تعدادات [Flags]
    /// لأنها تُخزَّن تركيباً من عدة قيم.
    /// </summary>
    public static void AddEnumChecks(ModelBuilder modelBuilder)
    {
        foreach (var entityType in modelBuilder.Model.GetEntityTypes().Where(e => e.BaseType is null && !e.IsOwned()))
        {
            var table = entityType.GetTableName();
            if (table is null)
            {
                continue;
            }

            foreach (var property in entityType.GetDeclaredProperties())
            {
                var enumType = Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType;
                var storedAsText = property.GetProviderClrType() == typeof(string) || property.GetValueConverter()?.ProviderClrType == typeof(string);
                if (!enumType.IsEnum || !storedAsText || enumType.IsDefined(typeof(FlagsAttribute), inherit: false))
                {
                    continue;
                }

                var column = property.GetColumnName();
                var name = $"CK_{table}_{column}";
                if (entityType.FindCheckConstraint(name) is null)
                {
                    var allowed = string.Join(", ", Enum.GetNames(enumType).Select(value => $"N'{value}'"));
                    entityType.AddCheckConstraint(name, $"[{column}] IN ({allowed})");
                }
            }
        }
    }
}
