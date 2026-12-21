using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace LegacyMigrationScanner.Core.Packages.NuGet;

/// <summary>A V3 feed from a nuget.config, with its credential when one was configured.</summary>
public sealed record NuGetConfigSource(string Name, Uri ServiceIndex, NuGetCredential? Credential);

/// <summary>Feeds read from one nuget.config, plus what was skipped and why (never containing secret values).</summary>
public sealed record NuGetConfigResult(IReadOnlyList<NuGetConfigSource> Sources, IReadOnlyList<string> Warnings);

/// <summary>
/// Reads <c>packageSources</c>, <c>disabledPackageSources</c> and <c>packageSourceCredentials</c> from a single
/// nuget.config, the way <c>dotnet restore</c> does for the parts that matter to the scanner:
/// <list type="bullet">
/// <item><c>ClearTextPassword</c> values may reference environment variables (<c>%FEED_PAT%</c>);</item>
/// <item>the <c>NuGetPackageSourceCredentials_&lt;name&gt;</c> environment variable (<c>Username=...;Password=...</c>) overrides the file;</item>
/// <item>encrypted <c>Password</c> values (Windows DPAPI) and credential providers are not supported - a warning says so.</item>
/// </list>
/// Only V3 http(s) feeds are kept; local folders and V2 feeds are skipped with a warning.
/// </summary>
public static partial class NuGetConfigFile
{
    public const string CredentialEnvironmentPrefix = "NuGetPackageSourceCredentials_";

    [GeneratedRegex("%(?<name>[A-Za-z_][A-Za-z0-9_]*)%", RegexOptions.CultureInvariant)]
    private static partial Regex EnvironmentReference();

    public static NuGetConfigResult Load(string path, Func<string, string?> getEnvironmentVariable)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(getEnvironmentVariable);
        XDocument doc;
        try
        {
            doc = XDocument.Load(path);
        }
        catch (XmlException ex)
        {
            throw new InvalidDataException($"Malformed nuget.config '{path}': {ex.Message}", ex);
        }

        return Parse(doc, getEnvironmentVariable);
    }

    internal static NuGetConfigResult Parse(XDocument doc, Func<string, string?> getEnvironmentVariable)
    {
        var root = doc.Root ?? throw new InvalidDataException("nuget.config has no root element.");
        var warnings = new List<string>();

        var declared = new List<(string Name, string Value, string? Protocol)>();
        foreach (var element in root.Element("packageSources")?.Elements() ?? [])
        {
            switch (element.Name.LocalName)
            {
                case "clear":
                    declared.Clear(); // only sources after <clear/> count
                    break;
                case "add" when Key(element) is { } key && (string?)element.Attribute("value") is { } value:
                    declared.RemoveAll(s => s.Name.Equals(key, StringComparison.OrdinalIgnoreCase));
                    declared.Add((key, value, (string?)element.Attribute("protocolVersion")));
                    break;
                case "remove" when Key(element) is { } key:
                    declared.RemoveAll(s => s.Name.Equals(key, StringComparison.OrdinalIgnoreCase));
                    break;
            }
        }

        var disabled = (root.Element("disabledPackageSources")?.Elements("add") ?? [])
            .Where(e => string.Equals((string?)e.Attribute("value"), "true", StringComparison.OrdinalIgnoreCase))
            .Select(Key)
            .OfType<string>()
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var sources = new List<NuGetConfigSource>();
        foreach (var (name, value, protocol) in declared)
        {
            if (disabled.Contains(name))
            {
                continue;
            }

            if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http"))
            {
                warnings.Add($"nuget.config source '{name}' skipped: only http(s) feeds are supported, not '{value}'.");
                continue;
            }

            if (!string.IsNullOrEmpty(uri.UserInfo))
            {
                warnings.Add($"nuget.config source '{name}' skipped: credentials in the URL are not supported; use packageSourceCredentials.");
                continue;
            }

            var isV3 = protocol == "3" || uri.AbsolutePath.EndsWith("/index.json", StringComparison.OrdinalIgnoreCase);
            if (!isV3)
            {
                warnings.Add($"nuget.config source '{name}' skipped: only NuGet V3 feeds (.../index.json) are supported.");
                continue;
            }

            var credential = ReadCredential(root, name, getEnvironmentVariable, warnings);
            if (credential is not null && uri.Scheme != Uri.UriSchemeHttps && !uri.IsLoopback)
            {
                warnings.Add($"Credentials for nuget.config source '{name}' ignored: the feed is not https.");
                credential = null;
            }

            sources.Add(new NuGetConfigSource(name, uri, credential));
        }

        return new NuGetConfigResult(sources, warnings);
    }

    private static NuGetCredential? ReadCredential(XElement root, string name, Func<string, string?> getEnvironmentVariable, List<string> warnings)
    {
        // Environment first: CI systems inject NuGetPackageSourceCredentials_<name> instead of writing secrets to disk.
        if (getEnvironmentVariable(CredentialEnvironmentPrefix + name) is { Length: > 0 } fromEnvironment)
        {
            var parts = fromEnvironment.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(p => p.Split('=', 2))
                .Where(p => p.Length == 2)
                .ToDictionary(p => p[0], p => p[1], StringComparer.OrdinalIgnoreCase);
            if (parts.TryGetValue("Password", out var envPassword) && envPassword.Length > 0)
            {
                return new NuGetCredential(parts.GetValueOrDefault("Username") ?? string.Empty, envPassword);
            }

            warnings.Add($"{CredentialEnvironmentPrefix}{name} ignored: expected 'Username=...;Password=...'.");
        }

        var section = root.Element("packageSourceCredentials")?.Elements()
            .FirstOrDefault(e => XmlConvert.DecodeName(e.Name.LocalName).Equals(name, StringComparison.OrdinalIgnoreCase));
        if (section is null)
        {
            return null;
        }

        var values = section.Elements("add")
            .Where(e => Key(e) is not null)
            .GroupBy(e => Key(e)!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => (string?)g.Last().Attribute("value") ?? string.Empty, StringComparer.OrdinalIgnoreCase);

        if (!values.TryGetValue("ClearTextPassword", out var password) || password.Length == 0)
        {
            warnings.Add(values.ContainsKey("Password")
                ? $"Credentials for nuget.config source '{name}' ignored: encrypted passwords are not supported; use ClearTextPassword with an environment variable (%FEED_PAT%) or {CredentialEnvironmentPrefix}{name}."
                : $"Credentials for nuget.config source '{name}' ignored: no ClearTextPassword.");
            return null;
        }

        var expanded = Expand(password, getEnvironmentVariable, out var missing);
        var username = Expand(values.GetValueOrDefault("Username") ?? string.Empty, getEnvironmentVariable, out var missingUser);
        missing.AddRange(missingUser);
        if (missing.Count > 0)
        {
            warnings.Add(string.Create(CultureInfo.InvariantCulture,
                $"Credentials for nuget.config source '{name}' ignored: environment variable(s) not set: {string.Join(", ", missing.Distinct(StringComparer.Ordinal))}."));
            return null;
        }

        return new NuGetCredential(username, expanded);
    }

    private static string Expand(string value, Func<string, string?> getEnvironmentVariable, out List<string> missing)
    {
        var unresolved = new List<string>();
        var result = EnvironmentReference().Replace(value, m =>
        {
            var name = m.Groups["name"].Value;
            if (getEnvironmentVariable(name) is { } resolved)
            {
                return resolved;
            }

            unresolved.Add(name);
            return m.Value;
        });
        missing = unresolved;
        return result;
    }

    private static string? Key(XElement element) => (string?)element.Attribute("key");
}
