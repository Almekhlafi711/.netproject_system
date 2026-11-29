using System.Collections.Concurrent;
using System.Reflection;
using System.Text;
using System.Xml.Linq;

namespace SmartRep.Infrastructure.Common.Persistence.Documentation;

/// <summary>
/// يقرأ تعليقات XML (///) التي يولّدها المترجم بجانب كل مجمّع (GenerateDocumentationFile في Directory.Build.props).
/// هذه التعليقات هي المصدر الوحيد لوصف الجداول والأعمدة: يكتب المطور التعليق العربي فوق الصنف أو الخاصية في
/// طبقة النطاق مرة واحدة، فيظهر في توثيق الكود وفي وصف الجدول/العمود داخل قاعدة البيانات معاً، فلا يختلفان أبداً.
/// </summary>
internal static class XmlDocumentation
{
    /// <summary>ملفات التوثيق المقروءة: مجمّع ← (معرّف العنصر في XML ← نص الملخص).</summary>
    private static readonly ConcurrentDictionary<Assembly, IReadOnlyDictionary<string, string>> LoadedFiles = new();

    /// <summary>ملخص نوع (صنف أو تعداد)، أو null إن لم يُكتب له تعليق.</summary>
    public static string? SummaryOf(Type type) => Find(type.Assembly, "T:" + XmlTypeName(type));

    /// <summary>
    /// ملخص خاصية أو حقل، يُقرأ من النوع الذي عرّفه فعلاً: فخاصية CreatedAtUtc الموروثة من الصنف الأساسي
    /// تأخذ تعليقها المكتوب هناك مرة واحدة لكل الجداول.
    /// </summary>
    public static string? SummaryOf(MemberInfo member)
    {
        if (member.DeclaringType is not { } declaringType)
        {
            return null;
        }

        var prefix = member is FieldInfo ? "F:" : "P:";
        return Find(declaringType.Assembly, $"{prefix}{XmlTypeName(declaringType)}.{member.Name}");
    }

    private static string? Find(Assembly assembly, string memberId) =>
        LoadedFiles.GetOrAdd(assembly, LoadFile).TryGetValue(memberId, out var summary) ? summary : null;

    /// <summary>اسم النوع كما يكتبه المترجم في ملف XML: الأنواع المتداخلة بنقطة، والعامة بتعريفها (Entity`1).</summary>
    private static string XmlTypeName(Type type)
    {
        var definition = type.IsGenericType ? type.GetGenericTypeDefinition() : type;
        return (definition.FullName ?? definition.Name).Replace('+', '.');
    }

    private static IReadOnlyDictionary<string, string> LoadFile(Assembly assembly)
    {
        var summaries = new Dictionary<string, string>(StringComparer.Ordinal);
        var xmlPath = string.IsNullOrEmpty(assembly.Location) ? null : Path.ChangeExtension(assembly.Location, ".xml");
        if (xmlPath is null || !File.Exists(xmlPath))
        {
            // مكتبات خارجية بلا ملف توثيق: تُوصف أعمدتها من القاموس العربي (ArabicGlossary)
            return summaries;
        }

        foreach (var member in XDocument.Load(xmlPath).Descendants("member"))
        {
            var memberId = (string?)member.Attribute("name");
            var summary = member.Element("summary");
            if (memberId is not null && summary is not null)
            {
                var text = ToSingleLine(summary);
                if (text.Length > 0)
                {
                    summaries.TryAdd(memberId, text);
                }
            }
        }

        return summaries;
    }

    /// <summary>نص الملخص في سطر واحد: المراجع (see cref) تصبح اسمها القصير، والمسافات والأسطر تُوحَّد.</summary>
    private static string ToSingleLine(XElement summary)
    {
        var text = new StringBuilder();
        foreach (var node in summary.DescendantNodes())
        {
            switch (node)
            {
                case XText part:
                    text.Append(part.Value);
                    break;
                case XElement { Name.LocalName: "see" or "seealso" or "paramref" or "typeparamref" } reference when reference.IsEmpty:
                    var target = (string?)reference.Attribute("cref")
                        ?? (string?)reference.Attribute("langword")
                        ?? (string?)reference.Attribute("name")
                        ?? string.Empty;
                    text.Append(ShortName(target));
                    break;
            }
        }

        return string.Join(' ', text.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>«T:SmartRep.Sales.Domain.Invoices.Invoice» ← «Invoice».</summary>
    private static string ShortName(string reference)
    {
        var name = reference.Split('(')[0];
        var lastDot = name.LastIndexOf('.');
        if (lastDot >= 0)
        {
            return name[(lastDot + 1)..];
        }

        var colon = name.IndexOf(':');
        return colon >= 0 ? name[(colon + 1)..] : name;
    }
}
