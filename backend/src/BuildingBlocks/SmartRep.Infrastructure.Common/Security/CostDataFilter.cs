using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.Http;
using SmartRep.Application.Abstractions.Security;

namespace SmartRep.Infrastructure.Common.Security;

/// <summary>
/// يحذف حقول <see cref="CostDataAttribute"/> من استجابات الـ HTTP لمن لا يملك <see cref="Permissions.Catalog.CostRead"/> (F3.13).
/// يُركَّب على مُحلِّل أنواع JSON للاستجابات وحدها، فلا يمس ما يُرسل إلى الـ ERP أو يُحفظ. وبلا طلب لا يُكتب الحقل.
/// </summary>
public static class CostDataFilter
{
    private static readonly object VisibleKey = new();
    private static readonly HttpContextAccessor Request = new();

    /// <summary>وصف الحقل في العقد.</summary>
    public const string Description = "تكلفة أو هامش: لا يُرسل إلا لمن يملك catalog.cost.read (F3.13).";

    public static bool IsCost(JsonPropertyInfo property) =>
        property.AttributeProvider?.IsDefined(typeof(CostDataAttribute), inherit: false) == true;

    /// <summary>معدِّل عقد JSON: يُكتب حقل التكلفة لمن يملك الصلاحية وحده.</summary>
    public static void Apply(JsonTypeInfo info)
    {
        if (info.Kind != JsonTypeInfoKind.Object)
        {
            return;
        }

        foreach (var property in info.Properties.Where(IsCost))
        {
            property.ShouldSerialize = static (_, _) => Visible();
        }
    }

    /// <summary>من التوكن نفسه (صلاحياته فيه موقَّعة)، مرة لكل طلب.</summary>
    private static bool Visible()
    {
        if (Request.HttpContext is not { } context)
        {
            return false;
        }

        if (context.Items.TryGetValue(VisibleKey, out var cached))
        {
            return (bool)cached!;
        }

        var visible = context.User.HasClaim(SmartRepClaimTypes.Permission, Permissions.Catalog.CostRead);
        context.Items[VisibleKey] = visible;
        return visible;
    }
}
