namespace SmartRep.Organization.Domain;

/// <summary>
/// توحيد صيغة الرموز (أحرف كبيرة بلا مسافات زائدة)، حتى لا يُعتبر «b01» و«B01 » رمزين مختلفين.
/// </summary>
public static class CodeFormat
{
    public const int MaxLength = 20;

    public static string Normalize(string code) => code.Trim().ToUpperInvariant();

    /// <summary>
    /// رمز صالح للترقيم الرسمي للمستندات (مثل INV-B01-2026-000123): حروف لاتينية وأرقام وشرطة، حتى 20 حرفاً. يُفحص به
    /// رمز الفرع الوارد من الـ ERP، وتفرضه القاعدة كذلك بقيد CHECK.
    /// </summary>
    public static bool IsValidDocumentCode(string code) =>
        code.Length is > 0 and <= MaxLength && code.All(c => char.IsAsciiLetterOrDigit(c) || c == '-');
}
