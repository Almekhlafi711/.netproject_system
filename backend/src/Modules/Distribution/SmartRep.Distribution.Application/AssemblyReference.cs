using System.Reflection;

namespace SmartRep.Distribution.Application;

public static class AssemblyReference
{
    public static readonly Assembly Assembly = typeof(AssemblyReference).Assembly;
}
