using System.Reflection;

namespace SmartRep.Organization.Application;

/// <summary>مرجع لمجمّع طبقة التطبيق، يُستخدم لتسجيل كل معالجاته ومحققاته تلقائياً.</summary>
public static class AssemblyReference
{
    public static readonly Assembly Assembly = typeof(AssemblyReference).Assembly;
}
