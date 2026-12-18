using System.IO.Compression;

namespace LegacyMigrationScanner.Core.Packages.NuGet;

/// <summary>
/// Infers target frameworks from the folder layout of a .nupkg (<c>lib/&lt;tfm&gt;/</c>, <c>ref/&lt;tfm&gt;/</c>) for
/// old packages whose nuspec declares no framework groups.
/// </summary>
public static class PackageLayout
{
    /// <summary>Pseudo-TFM for assemblies placed directly in <c>lib/</c>: NuGet treats them as .NET Framework.</summary>
    public const string LibRootFramework = ".NETFramework";

    private static readonly string[] AssemblyExtensions = [".dll", ".exe", ".winmd"];

    /// <summary>
    /// Distinct framework folders that contain at least one file (an assembly or the <c>_._</c> placeholder, which
    /// declares support without an assembly). Empty when the package has no lib/ or ref/ content
    /// (content-, build- or tools-only packages).
    /// </summary>
    public static IReadOnlyList<string> ReadFrameworks(Stream nupkg)
    {
        ArgumentNullException.ThrowIfNull(nupkg);
        try
        {
            using var zip = new ZipArchive(nupkg, ZipArchiveMode.Read, leaveOpen: true);
            return ReadFrameworks(zip.Entries.Select(e => e.FullName));
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidDataException("Package is not a valid .nupkg archive: " + ex.Message, ex);
        }
    }

    internal static IReadOnlyList<string> ReadFrameworks(IEnumerable<string> entryNames)
    {
        var frameworks = new List<string>();
        foreach (var raw in entryNames)
        {
            // Entry names are OPC part names: '+' in "portable-net45+win8" is stored as %2B.
            var segments = Uri.UnescapeDataString(raw).Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (segments.Length < 2 || !(segments[0].Equals("lib", StringComparison.OrdinalIgnoreCase)
                                         || segments[0].Equals("ref", StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            string? framework = segments.Length switch
            {
                2 when segments[0].Equals("lib", StringComparison.OrdinalIgnoreCase) && IsAssembly(segments[1]) => LibRootFramework,
                > 2 => segments[1],
                _ => null,
            };

            if (framework is not null && !frameworks.Contains(framework, StringComparer.OrdinalIgnoreCase))
            {
                frameworks.Add(framework);
            }
        }

        return frameworks;
    }

    private static bool IsAssembly(string fileName) =>
        AssemblyExtensions.Any(ext => fileName.EndsWith(ext, StringComparison.OrdinalIgnoreCase));
}
