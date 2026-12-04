using System.Text.RegularExpressions;

namespace SmartRep.Catalog.Domain;

/// <summary>رموز الفئات والأصناف والقوائم كما ترد من الـ ERP: حروف لاتينية وأرقام وشرطة، وتُحفظ بأحرف كبيرة.</summary>
public static partial class CatalogCode
{
    public static string Normalize(string code) => code.Trim().ToUpperInvariant();

    public static bool IsValid(string normalized, int maxLength) =>
        normalized.Length > 0 && normalized.Length <= maxLength && Pattern().IsMatch(normalized);

    /// <summary>النص المنظَّف، أو null للفارغ.</summary>
    public static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    [GeneratedRegex("^[A-Z0-9-]+$")]
    private static partial Regex Pattern();
}
