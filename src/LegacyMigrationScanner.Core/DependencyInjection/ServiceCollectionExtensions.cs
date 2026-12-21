using LegacyMigrationScanner.Core;
using LegacyMigrationScanner.Core.Analyzers;
using LegacyMigrationScanner.Core.Deep;
using LegacyMigrationScanner.Core.Packages;
using LegacyMigrationScanner.Core.Packages.Caching;
using LegacyMigrationScanner.Core.Rules;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

// Extension methods live in the DI namespace by convention so they are discoverable without extra usings.
namespace Microsoft.Extensions.DependencyInjection;

public static class ServiceCollectionExtensions
{
    /// <summary>Registers the scanner, analyzers, package resolution (with HTTP client) and defaults.</summary>
    public static IServiceCollection AddLegacyMigrationScanner(this IServiceCollection services, Action<ScannerOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        var options = services.AddOptions<ScannerOptions>();
        if (configure is not null)
        {
            options.Configure(configure);
        }

        options.Validate(o => o.HoursPerPoint > 0, "HoursPerPoint must be positive.")
            .Validate(o => o.MaxConcurrentLookups > 0, "MaxConcurrentLookups must be positive.")
            .Validate(o => o.NuGetSources.All(s => s.IsAbsoluteUri && s.Scheme is "https" or "http" or "file"), "NuGet sources must be absolute http(s) URLs.")
            .Validate(o => o.TargetFramework is null || ModernTargetFramework.TryParse(o.TargetFramework) is not null,
                "TargetFramework must be a modern .NET TFM such as net8.0 or net8.0-windows.");

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton(sp => RuleCatalog.LoadWithOverrides(sp.GetRequiredService<IOptions<ScannerOptions>>().Value.RulesOverridePath));
        services.TryAddSingleton(_ => PackageCatalog.LoadDefault());

        // Analyzer registration order does not matter: findings are sorted after analysis.
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IProjectAnalyzer, ProjectStructureAnalyzer>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IProjectAnalyzer, FileArtifactAnalyzer>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IProjectAnalyzer, ConfigAnalyzer>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IProjectAnalyzer, CodeAnalyzer>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IProjectAnalyzer, PackageAnalyzer>());
        // Deep-mode analyzers (ADR 0005) are no-ops unless the context carries compilations.
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IProjectAnalyzer, SemanticCodeAnalyzer>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IProjectAnalyzer, BinaryReferenceAnalyzer>());

        services.AddHttpClient(NuGetFeedClientFactory.HttpClientName, (sp, client) =>
        {
            client.Timeout = sp.GetRequiredService<IOptions<ScannerOptions>>().Value.RequestTimeout;
            client.DefaultRequestHeaders.UserAgent.ParseAdd($"LegacyMigrationScanner/{MigrationScanner.ToolVersion}");
        });
        services.TryAddSingleton<INuGetFeedClientFactory, NuGetFeedClientFactory>();
        services.TryAddSingleton<IPackageCache>(sp =>
            sp.GetRequiredService<IOptions<ScannerOptions>>().Value.CacheDirectory is null
                ? new NullPackageCache()
                : ActivatorUtilities.CreateInstance<FilePackageCache>(sp));
        services.TryAddSingleton<IPackageCompatibilityService, PackageCompatibilityService>();
        services.TryAddSingleton<IReferenceAssemblyProvider, NuGetReferenceAssemblyProvider>();
        services.TryAddSingleton<IModernApiCatalogProvider, NuGetModernApiCatalogProvider>();
        services.TryAddSingleton<IDeepModelBuilder, DeepModelBuilder>();
        services.TryAddSingleton<IMigrationScanner, MigrationScanner>();

        return services;
    }
}
