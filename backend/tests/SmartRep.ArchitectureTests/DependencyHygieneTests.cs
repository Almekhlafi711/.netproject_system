using System.Xml.Linq;

namespace SmartRep.ArchitectureTests;

/// <summary>
/// نظافة الاعتماديات (F0.4، المعيار 33 في docs/engineering/tech-stack.md): كل إصدار في <c>Directory.Packages.props</c> تستخدمه
/// حزمة في مشروع، إلا التثبيتات الأمنية للحزم غير المباشرة؛ ولا مشروع يكتب إصداراً لحزمة. فلا تتراكم حزم معرّفة بلا
/// استخدام (كما كانت OpenIddict وRespawn) ولا تتعارض الإصدارات بين الوحدات.
/// </summary>
public sealed class DependencyHygieneTests
{
    /// <summary>مجموعة التثبيتات الأمنية: إصدارات تُفرض على حزم تأتي بشكل غير مباشر، فلا يشير إليها مشروع.</summary>
    private const string SecurityPinsLabel = "Security pins";

    [Fact]
    public void EveryCentralPackageVersion_IsReferenced_OrIsASecurityPin()
    {
        var root = BackendRoot();
        var versions = XDocument.Load(Path.Combine(root, "Directory.Packages.props")).Descendants("PackageVersion")
            .Where(v => (string?)v.Parent?.Attribute("Label") != SecurityPinsLabel)
            .Select(v => (string)v.Attribute("Include")!)
            .ToList();
        var referenced = ProjectFiles(root)
            .SelectMany(f => XDocument.Load(f).Descendants("PackageReference"))
            .Select(r => (string)r.Attribute("Include")!)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var unused = versions.Where(v => !referenced.Contains(v)).Order(StringComparer.Ordinal).ToList();

        Assert.True(unused.Count == 0,
            "حزم معرّفة في Directory.Packages.props ولا يستخدمها أي مشروع؛ احذفها، أو انقلها إلى مجموعة " +
            $"«{SecurityPinsLabel}» بسبب موثق إن كانت تثبيتاً أمنياً لحزمة غير مباشرة:\n{string.Join("\n", unused)}");
    }

    [Fact]
    public void NoProject_SetsAPackageVersion()
    {
        var versioned = ProjectFiles(BackendRoot())
            .SelectMany(f => XDocument.Load(f).Descendants("PackageReference")
                .Where(r => r.Attribute("Version") is not null || r.Attribute("VersionOverride") is not null)
                .Select(r => $"{Path.GetFileName(f)}: {(string?)r.Attribute("Include")}"))
            .ToList();

        Assert.True(versioned.Count == 0, $"الإصدار يُكتب في Directory.Packages.props وحده:\n{string.Join("\n", versioned)}");
    }

    /// <summary>ملفات المشاريع والخصائص المشتركة (عدا Directory.Packages.props نفسه وناتج البناء).</summary>
    private static IEnumerable<string> ProjectFiles(string root) =>
        Directory.EnumerateFiles(root, "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)
                        || f.EndsWith(".props", StringComparison.OrdinalIgnoreCase)
                        || f.EndsWith(".targets", StringComparison.OrdinalIgnoreCase))
            .Where(f => !Path.GetFileName(f).Equals("Directory.Packages.props", StringComparison.OrdinalIgnoreCase))
            .Where(f => !f.Split(Path.DirectorySeparatorChar).Any(part => part is "bin" or "obj"));

    /// <summary>مجلد backend (الذي فيه Directory.Packages.props) انطلاقاً من مكان تشغيل الاختبارات.</summary>
    private static string BackendRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Directory.Packages.props")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new DirectoryNotFoundException("لم يُعثر على مجلد backend (Directory.Packages.props).");
    }
}
