using System.Globalization;
using System.Text.RegularExpressions;

namespace LegacyMigrationScanner.Core.Packages.NuGet;

/// <summary>Decides whether a nuspec target framework (long or short form) can be consumed by modern .NET.</summary>
public static partial class TargetFrameworkClassifier
{
    // Short forms: netstandard2.0, netcoreapp3.1, net8.0, net6.0-windows; long forms: .NETStandard2.0, .NETCoreApp3.1, net5.0
    [GeneratedRegex(@"^(?:\.?netstandard|\.?netcoreapp)\d", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex StandardOrCore();

    [GeneratedRegex(@"^net(?<major>\d+)\.\d+(?:-[a-z]+[\d.]*)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ModernNet();

    [GeneratedRegex(@"^\.NETStandard(?<v>\d+(?:\.\d+)*)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LongNetStandard();

    [GeneratedRegex(@"^net4(?<minor>\d+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NetFramework4();

    // PCL members that make a portable profile equivalent to a netstandard1.x one (NuGet's PCL-to-netstandard mapping).
    private static readonly string[] NetStandardPortableMembers = ["win8", "netcore45", "win81", "netcore451", "wpa81"];

    public static bool IsModern(string? targetFramework)
    {
        if (string.IsNullOrWhiteSpace(targetFramework))
        {
            return false;
        }

        var tfm = targetFramework.Trim();
        if (StandardOrCore().IsMatch(tfm))
        {
            // netstandard1.0 - 1.2 are technically consumable, but such packages usually also need
            // NETStandard.Library shims; still compatible, so accept all netstandard versions.
            return true;
        }

        if (tfm.StartsWith("portable-", StringComparison.OrdinalIgnoreCase))
        {
            return IsNetStandardPortable(tfm["portable-".Length..]);
        }

        var modern = ModernNet().Match(tfm);
        return modern.Success && int.Parse(modern.Groups["major"].Value, CultureInfo.InvariantCulture) >= 5;
    }

    /// <summary>
    /// A portable class library profile (e.g. <c>net45+win8+wpa81</c>) is consumable by modern .NET when it includes
    /// .NET Framework 4.5+ and a Windows 8 / Windows Phone 8.1 store target - NuGet maps such profiles to netstandard1.x.
    /// </summary>
    private static bool IsNetStandardPortable(string profile)
    {
        var members = profile.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var hasNet45 = members.Any(m => NetFramework4().Match(m) is { Success: true } match
                                        && int.Parse(match.Groups["minor"].Value[..1], CultureInfo.InvariantCulture) >= 5);
        return hasNet45 && members.Any(m => NetStandardPortableMembers.Contains(m, StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>True for a modern TFM restricted to Windows (e.g. net8.0-windows).</summary>
    public static bool IsWindowsOnly(string targetFramework) =>
        targetFramework?.Contains("-windows", StringComparison.OrdinalIgnoreCase) ?? false;

    /// <summary>Converts ".NETStandard2.0" to "netstandard2.0" for display; other values are returned lower-cased.</summary>
    public static string ToShortName(string targetFramework)
    {
        ArgumentNullException.ThrowIfNull(targetFramework);
        var match = LongNetStandard().Match(targetFramework);
        if (match.Success)
        {
            return "netstandard" + match.Groups["v"].Value;
        }

        return targetFramework.StartsWith(".NETCoreApp", StringComparison.OrdinalIgnoreCase)
            ? "netcoreapp" + targetFramework[".NETCoreApp".Length..]
            : targetFramework.ToLowerInvariant();
    }
}
