using LegacyMigrationScanner.Core.Packages.NuGet;
using LegacyMigrationScanner.Tests.Infrastructure;

namespace LegacyMigrationScanner.Tests.Packages;

public class PackageLayoutTests
{
    [Fact]
    public void ReadFrameworks_CollectsLibAndRefFolders()
    {
        var frameworks = PackageLayout.ReadFrameworks([
            "lib/net45/A.dll",
            "lib/net45/A.xml",
            "ref/netstandard2.0/A.dll",
            "lib/netstandard2.0/_._",
            "lib/portable-net45%2Bwin8/A.dll",
            "content/readme.txt",
            "tools/install.ps1",
            "A.nuspec",
        ]);

        Assert.Equal(["net45", "netstandard2.0", "portable-net45+win8"], frameworks);
    }

    [Fact]
    public void ReadFrameworks_LibRootAssembly_IsNetFramework()
    {
        Assert.Equal([PackageLayout.LibRootFramework], PackageLayout.ReadFrameworks(["lib/A.dll", "lib/readme.txt"]));
    }

    [Fact]
    public void ReadFrameworks_FromArchive()
    {
        using var stream = new MemoryStream(TestHelpers.Nupkg(("lib/net40/A.dll", [1]), ("content/a.js", [1])));

        Assert.Equal(["net40"], PackageLayout.ReadFrameworks(stream));
    }

    [Fact]
    public void ReadFrameworks_NotAZip_Throws()
    {
        using var stream = new MemoryStream([1, 2, 3, 4]);

        Assert.Throws<InvalidDataException>(() => PackageLayout.ReadFrameworks(stream));
    }
}
