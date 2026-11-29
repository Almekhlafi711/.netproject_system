namespace SmartRep.Organization.Domain;

/// <summary>
/// توحيد صيغة الرموز (أحرف كبيرة بلا مسافات زائدة)، حتى لا يُعتبر «b01» و«B01 » رمزين مختلفين.
/// </summary>
public static class CodeFormat
{
    public const int MaxLength = 20;

    public static string Normalize(string code) => code.Trim().ToUpperInvariant();
}
