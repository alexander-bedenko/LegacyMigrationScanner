using LegacyMigrationScanner.Core.Diagnostics;
using LegacyMigrationScanner.Core.Packages;
using LegacyMigrationScanner.Core.Packages.NuGet;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LegacyMigrationScanner.Core.Deep;

/// <summary>The API surface deep mode checks .NET Framework types against, with a warning when it had to fall back.</summary>
public sealed record ModernApiCatalogResult(ModernApiCatalog Catalog, string? Warning);

public interface IModernApiCatalogProvider
{
    Task<ModernApiCatalogResult> GetCatalogAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Without <see cref="ScannerOptions.TargetFramework"/> the tool's own runtime is the API surface. With a target such as
/// <c>net8.0</c> it downloads the targeting packs (<c>Microsoft.NETCore.App.Ref</c>, plus
/// <c>Microsoft.WindowsDesktop.App.Ref</c> for <c>-windows</c>) of the latest stable patch once, keeps their
/// <c>ref/&lt;tfm&gt;</c> DLLs under <c>&lt;cache&gt;/refasm</c> forever (patches do not change the public surface) and
/// falls back to the tool runtime with a warning when they cannot be obtained.
/// </summary>
public sealed class NuGetModernApiCatalogProvider : IModernApiCatalogProvider
{
    private readonly INuGetFeedClientFactory _feeds;
    private readonly ScannerOptions _options;
    private readonly ILogger<NuGetModernApiCatalogProvider> _logger;
    private readonly Lazy<Task<ModernApiCatalogResult>> _catalog;

    public NuGetModernApiCatalogProvider(INuGetFeedClientFactory feeds, IOptions<ScannerOptions> options, ILogger<NuGetModernApiCatalogProvider> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        _feeds = feeds;
        _options = options.Value;
        _logger = logger;
        _catalog = new Lazy<Task<ModernApiCatalogResult>>(() => ResolveAsync(CancellationToken.None));
    }

    public Task<ModernApiCatalogResult> GetCatalogAsync(CancellationToken cancellationToken) => _catalog.Value.WaitAsync(cancellationToken);

    private async Task<ModernApiCatalogResult> ResolveAsync(CancellationToken cancellationToken)
    {
        if (ModernTargetFramework.TryParse(_options.TargetFramework) is not { } target)
        {
            return new ModernApiCatalogResult(ModernApiCatalog.Current, null);
        }

        var directories = new List<string>();
        var sources = new List<string>();
        foreach (var package in target.Packages)
        {
            var (directory, version, error) = await ResolvePackageAsync(package, target, cancellationToken);
            if (directory is null)
            {
                return new ModernApiCatalogResult(ModernApiCatalog.Current,
                    $"Deep analysis: {package} for {target} is unavailable ({error}); API availability is checked against " +
                    $"the tool runtime ({ModernApiCatalog.Current.Target}) instead.");
            }

            directories.Add(directory);
            sources.Add($"{package} {version}");
        }

        return new ModernApiCatalogResult(ModernApiCatalog.FromDirectories(directories, target.ToString(), string.Join(" + ", sources)), null);
    }

    private async Task<(string? Directory, string? Version, string? Error)> ResolvePackageAsync(
        string packageId, ModernTargetFramework target, CancellationToken cancellationToken)
    {
        var root = Path.Combine(_options.ReferenceAssembliesDirectory, packageId.ToUpperInvariant());
        var folder = Path.Combine("ref", target.Moniker);
        if (CachedVersion(root, target, folder) is { } cached)
        {
            return (Path.Combine(root, cached, folder), cached, null);
        }

        if (_options.Offline)
        {
            Log.ReferenceAssembliesUnavailable(_logger, packageId, "offline mode and not in the cache");
            return (null, null, "offline mode and not in the cache");
        }

        var errors = new List<string>();
        foreach (var source in _options.EffectiveNuGetSources)
        {
            var temp = Path.Combine(Path.GetTempPath(), "lms-refpack-" + Guid.NewGuid().ToString("N"));
            try
            {
                var feed = _feeds.Create(source);
                var versions = await feed.GetVersionsAsync(packageId, cancellationToken);
                if (LatestPatch(versions ?? [], target) is not { } version)
                {
                    continue;
                }

                Directory.CreateDirectory(temp);
                var nupkg = Path.Combine(temp, "package.nupkg");
                Log.DownloadingReferenceAssemblies(_logger, packageId, version, source);
                bool found;
                await using (var file = File.Create(nupkg))
                {
                    found = await feed.DownloadPackageAsync(packageId, version, file, cancellationToken);
                }

                if (!found)
                {
                    continue;
                }

                var staging = Path.Combine(temp, "extracted");
                NuGetReferenceAssemblyProvider.ExtractAssemblies(nupkg, staging, "ref/" + target.Moniker + "/");
                if (!Directory.Exists(Path.Combine(staging, folder)))
                {
                    throw new InvalidDataException($"{packageId} {version} has no {folder.Replace('\\', '/')} folder.");
                }

                var normalized = NuGetVersion.Normalize(version);
                NuGetReferenceAssemblyProvider.Publish(staging, Path.Combine(root, normalized));
                return (Path.Combine(root, normalized, folder), normalized, null);
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or UnauthorizedAccessException
                                           or System.Text.Json.JsonException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
            {
                Log.ReferenceAssembliesUnavailable(_logger, packageId, $"{source}: {ex.Message}");
                errors.Add($"{source.Host}: {ex.Message}");
            }
            finally
            {
                NuGetReferenceAssemblyProvider.TryDelete(temp);
            }
        }

        var reason = errors.Count > 0 ? string.Join("; ", errors) : $"no stable {target.Moniker} version on the configured feeds";
        Log.ReferenceAssembliesUnavailable(_logger, packageId, reason);
        return (null, null, reason);
    }

    /// <summary>Highest stable <c>major.minor.*</c> version, e.g. 8.0.11 for net8.0.</summary>
    internal static string? LatestPatch(IEnumerable<string> versions, ModernTargetFramework target)
    {
        var prefix = $"{target.Major}.{target.Minor}.";
        return versions
            .Where(v => v.StartsWith(prefix, StringComparison.Ordinal) && !NuGetVersion.IsPrerelease(v))
            .Max(NuGetVersion.Comparer);
    }

    private static string? CachedVersion(string root, ModernTargetFramework target, string folder)
    {
        if (!Directory.Exists(root))
        {
            return null;
        }

        var complete = Directory.EnumerateDirectories(root)
            .Where(d => File.Exists(Path.Combine(d, NuGetReferenceAssemblyProvider.MarkerFile)) && Directory.Exists(Path.Combine(d, folder)))
            .Select(Path.GetFileName)
            .OfType<string>();
        return LatestPatch(complete, target);
    }
}
