using LegacyMigrationScanner.Core.Deep;
using LegacyMigrationScanner.Tests.Infrastructure;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Extensions.DependencyInjection;

namespace LegacyMigrationScanner.Tests.Deep;

public sealed class ModernApiCatalogProviderTests : IDisposable
{
    private static readonly Lazy<MetadataReference[]> Net48 = new(() =>
        [.. Directory.EnumerateFiles(TestHelpers.Net48ReferenceAssemblies, "*.dll")
            .Where(f => Path.GetFileName(f) is "mscorlib.dll" or "System.dll")
            .Select(f => MetadataReference.CreateFromFile(f))]);

    private readonly string _cache = TestHelpers.CreateTempDirectory();

    public void Dispose() => Directory.Delete(_cache, recursive: true);

    /// <summary>A targeting pack whose single ref assembly declares <paramref name="typeName"/>.</summary>
    private static byte[] TargetingPack(string moniker, string typeName)
    {
        var ns = typeName[..typeName.LastIndexOf('.')];
        var name = typeName[(typeName.LastIndexOf('.') + 1)..];
        var compilation = CSharpCompilation.Create("Fake.Ref", [CSharpSyntaxTree.ParseText($"namespace {ns} {{ public class {name} {{ }} }}")],
            Net48.Value, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var dll = new MemoryStream();
        Assert.True(compilation.Emit(dll).Success);
        return TestHelpers.Nupkg(($"ref/{moniker}/Fake.Ref.dll", dll.ToArray()), ($"ref/{moniker}/Fake.Ref.xml", [0x3C]));
    }

    private async Task<ModernApiCatalogResult> GetAsync(FakeNuGetFeed? feed, string target)
    {
        await using var services = TestHelpers.BuildServices(o =>
        {
            o.TargetFramework = target;
            o.ReferenceAssembliesDirectory = _cache;
            if (feed is not null)
            {
                o.NuGetSources.Add(FakeNuGetFeed.ServiceIndex);
            }
        }, feed);
        return await services.GetRequiredService<IModernApiCatalogProvider>().GetCatalogAsync(CancellationToken.None);
    }

    private static FakeNuGetFeed FeedWithNetCore() => new FakeNuGetFeed()
        .WithPackage(ModernTargetFramework.NetCorePackage, ("8.0.2", []), ("8.0.11", []), ("8.0.12-rc.1", []), ("9.0.0", []))
        .WithNupkg(ModernTargetFramework.NetCorePackage, "8.0.11", TargetingPack("net8.0", "Contoso.OnlyInNet8"));

    [Fact]
    public async Task Target_UsesLatestStablePatchOfTheTargetingPack()
    {
        var feed = FeedWithNetCore();

        var result = await GetAsync(feed, "net8.0");

        Assert.Null(result.Warning);
        Assert.Equal("net8.0", result.Catalog.Target);
        Assert.Equal("Microsoft.NETCore.App.Ref 8.0.11", result.Catalog.Source);
        Assert.True(result.Catalog.ContainsType("Contoso.OnlyInNet8"));
        Assert.False(result.Catalog.ContainsType("System.Object")); // only the target's surface, not the tool runtime
        Assert.DoesNotContain(feed.Requests, u => u.AbsoluteUri.Contains("8.0.2/", StringComparison.Ordinal));
    }

    [Fact]
    public async Task DownloadedPack_IsReusedOffline()
    {
        await GetAsync(FeedWithNetCore(), "net8.0");

        var offline = await GetAsync(feed: null, "net8.0");

        Assert.Null(offline.Warning);
        Assert.True(offline.Catalog.ContainsType("Contoso.OnlyInNet8"));
    }

    [Fact]
    public async Task DamagedCachedPack_IsDownloadedAgain()
    {
        await GetAsync(FeedWithNetCore(), "net8.0");
        var cached = Path.Combine(_cache, ModernTargetFramework.NetCorePackage.ToUpperInvariant(), "8.0.11");
        Directory.Delete(Path.Combine(cached, "ref"), recursive: true); // marker left behind

        var offline = await GetAsync(feed: null, "net8.0");
        var online = await GetAsync(FeedWithNetCore(), "net8.0");

        Assert.Same(ModernApiCatalog.Current, offline.Catalog);
        Assert.NotNull(offline.Warning);
        Assert.Null(online.Warning);
        Assert.True(online.Catalog.ContainsType("Contoso.OnlyInNet8"));
    }

    [Fact]
    public async Task OfflineWithoutCache_FallsBackToToolRuntime_WithWarning()
    {
        var result = await GetAsync(feed: null, "net8.0");

        Assert.Same(ModernApiCatalog.Current, result.Catalog);
        Assert.Contains("offline mode", result.Warning, StringComparison.Ordinal);
        Assert.Contains(ModernApiCatalog.Current.Target, result.Warning, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WindowsTarget_AddsWindowsDesktopPack()
    {
        var feed = FeedWithNetCore()
            .WithPackage(ModernTargetFramework.WindowsDesktopPackage, ("8.0.11", []))
            .WithNupkg(ModernTargetFramework.WindowsDesktopPackage, "8.0.11", TargetingPack("net8.0", "System.Windows.Forms.Form"));

        var result = await GetAsync(feed, "net8.0-windows");

        Assert.Null(result.Warning);
        Assert.Equal("net8.0-windows", result.Catalog.Target);
        Assert.True(result.Catalog.ContainsType("Contoso.OnlyInNet8"));
        Assert.True(result.Catalog.ContainsType("System.Windows.Forms.Form"));
        Assert.Contains("Microsoft.WindowsDesktop.App.Ref 8.0.11", result.Catalog.Source, StringComparison.Ordinal);
    }

    [Fact]
    public async Task MissingWindowsDesktopPack_FallsBack_NamingThePack()
    {
        var result = await GetAsync(FeedWithNetCore(), "net8.0-windows");

        Assert.Same(ModernApiCatalog.Current, result.Catalog);
        Assert.Contains(ModernTargetFramework.WindowsDesktopPackage, result.Warning, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NoTarget_IsTheToolRuntime_WithoutNetwork()
    {
        var feed = new FakeNuGetFeed();

        await using var services = TestHelpers.BuildServices(o => o.NuGetSources.Add(FakeNuGetFeed.ServiceIndex), feed);
        var result = await services.GetRequiredService<IModernApiCatalogProvider>().GetCatalogAsync(CancellationToken.None);

        Assert.Same(ModernApiCatalog.Current, result.Catalog);
        Assert.Empty(feed.Requests);
    }

    [Theory]
    [InlineData("net8.0", 8, 0, false)]
    [InlineData("NET10.0", 10, 0, false)]
    [InlineData("net8.0-windows", 8, 0, true)]
    [InlineData("net9.0-windows10.0.19041.0", 9, 0, true)]
    public void Parse_AcceptsModernTfms(string value, int major, int minor, bool windows) =>
        Assert.Equal(new ModernTargetFramework(major, minor, windows), ModernTargetFramework.TryParse(value));

    [Theory]
    [InlineData("net48")]
    [InlineData("netcoreapp3.1")]
    [InlineData("netstandard2.0")]
    [InlineData("net4.8")]
    [InlineData("net8.0-android")]
    [InlineData("")]
    public void Parse_RejectsOtherTfms(string value) => Assert.Null(ModernTargetFramework.TryParse(value));
}
