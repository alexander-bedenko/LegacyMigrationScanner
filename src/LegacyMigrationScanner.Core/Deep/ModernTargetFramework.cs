using System.Globalization;
using System.Text.RegularExpressions;

namespace LegacyMigrationScanner.Core.Deep;

/// <summary>A modern .NET migration target such as <c>net8.0</c> or <c>net8.0-windows</c> (the <c>--target</c> option).</summary>
public sealed partial record ModernTargetFramework(int Major, int Minor, bool Windows)
{
    public const string NetCorePackage = "Microsoft.NETCore.App.Ref";
    public const string WindowsDesktopPackage = "Microsoft.WindowsDesktop.App.Ref";

    [GeneratedRegex(@"^net(?<major>\d+)\.(?<minor>\d+)(?<windows>-windows(?:\d+(?:\.\d+)*)?)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();

    /// <summary>The TFM folder inside the targeting packs: <c>ref/net8.0/</c>.</summary>
    public string Moniker => string.Create(CultureInfo.InvariantCulture, $"net{Major}.{Minor}");

    /// <summary>Targeting packs whose reference assemblies make up the API surface of this target.</summary>
    public IReadOnlyList<string> Packages => Windows ? [NetCorePackage, WindowsDesktopPackage] : [NetCorePackage];

    public override string ToString() => Moniker + (Windows ? "-windows" : string.Empty);

    /// <summary>Accepts net5.0 and later, optionally with a -windows suffix; null otherwise.</summary>
    public static ModernTargetFramework? TryParse(string? value)
    {
        var match = value is null ? Match.Empty : Pattern().Match(value.Trim());
        if (!match.Success)
        {
            return null;
        }

        var major = int.Parse(match.Groups["major"].Value, CultureInfo.InvariantCulture);
        var minor = int.Parse(match.Groups["minor"].Value, CultureInfo.InvariantCulture);
        return major >= 5 ? new ModernTargetFramework(major, minor, match.Groups["windows"].Success) : null;
    }
}
