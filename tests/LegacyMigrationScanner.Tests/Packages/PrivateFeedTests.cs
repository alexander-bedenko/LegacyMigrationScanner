using LegacyMigrationScanner.Core.Packages;
using LegacyMigrationScanner.Core.Packages.NuGet;
using LegacyMigrationScanner.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace LegacyMigrationScanner.Tests.Packages;

public class PrivateFeedTests
{
    private static readonly NuGetCredential Credential = new("build", "s3cr3t-pat");
    private static readonly string ExpectedHeader = Credential.ToHeader().ToString();

    private static async Task<PackageCompatibility> ResolveAsync(FakeNuGetFeed feed, NuGetCredential? credential)
    {
        await using var services = TestHelpers.BuildServices(o =>
        {
            o.NuGetSources.Add(FakeNuGetFeed.ServiceIndex);
            if (credential is not null)
            {
                o.NuGetCredentials[FakeNuGetFeed.ServiceIndex] = credential;
            }
        }, feed);

        var package = new PackageIdentity("Contoso.Internal", "1.0.0");
        return (await services.GetRequiredService<IPackageCompatibilityService>().ResolveAsync([package], CancellationToken.None))[package.Key];
    }

    [Fact]
    public async Task Credentials_AreSentAsBasicAuth_AndUnlockTheFeed()
    {
        var feed = new FakeNuGetFeed().WithPackage("Contoso.Internal", ("1.0.0", [".NETStandard2.0"])).RequireAuthorization(ExpectedHeader);

        var result = await ResolveAsync(feed, Credential);

        Assert.Equal(PackageStatus.Compatible, result.Status);
        Assert.All(feed.Authorizations, a => Assert.Equal(ExpectedHeader, a.Authorization));
    }

    [Fact]
    public async Task MissingCredentials_ExplainHowToConfigureThem()
    {
        var feed = new FakeNuGetFeed().WithPackage("Contoso.Internal", ("1.0.0", [".NETStandard2.0"])).RequireAuthorization(ExpectedHeader);

        var result = await ResolveAsync(feed, credential: null);

        Assert.Equal(PackageStatus.Unknown, result.Status);
        Assert.Contains("HTTP 401", result.Reason, StringComparison.Ordinal);
        Assert.Contains("--nuget-config", result.Reason, StringComparison.Ordinal);
        Assert.Single(feed.Requests); // 401 is not retried
    }

    [Fact]
    public async Task RejectedCredentials_AreReported_WithoutLeakingThem()
    {
        var feed = new FakeNuGetFeed().WithPackage("Contoso.Internal", ("1.0.0", [".NETStandard2.0"])).RequireAuthorization("Basic other");

        var result = await ResolveAsync(feed, Credential);

        Assert.Contains("credentials were rejected", result.Reason, StringComparison.Ordinal);
        Assert.DoesNotContain(Credential.Password, result.Reason, StringComparison.Ordinal);
        Assert.DoesNotContain(ExpectedHeader, result.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Credentials_AreNotSentToAnotherHost()
    {
        // Flat container served from a CDN host: only the service index request may carry the credential.
        var feed = new FakeNuGetFeed("https://cdn.test/flat/").WithPackage("Contoso.Internal", ("1.0.0", [".NETStandard2.0"]));

        var result = await ResolveAsync(feed, Credential);

        Assert.Equal(PackageStatus.Compatible, result.Status);
        Assert.All(feed.Authorizations, a => Assert.Equal(a.Url.Host == "feed.test" ? ExpectedHeader : null, a.Authorization));
        Assert.Contains(feed.Authorizations, a => a.Url.Host == "cdn.test");
    }

    [Theory]
    [InlineData("https://feed.test/v3/index.json", "https://feed.test/flat/a/index.json", true)]
    [InlineData("https://feed.test/v3/index.json", "https://FEED.test/flat/a/index.json", true)]
    [InlineData("https://feed.test/v3/index.json", "https://cdn.test/flat/a/index.json", false)]
    [InlineData("https://feed.test/v3/index.json", "https://feed.test:8443/flat/a/index.json", false)]
    [InlineData("https://feed.test/v3/index.json", "http://feed.test/flat/a/index.json", false)]
    [InlineData("http://feed.test/v3/index.json", "http://feed.test/flat/a/index.json", false)]
    [InlineData("http://localhost:5555/v3/index.json", "http://localhost:5555/flat/a/index.json", true)]
    public void MayAuthenticate_RequiresSameOriginOverHttps(string serviceIndex, string url, bool expected) =>
        Assert.Equal(expected, NuGetFeedClient.MayAuthenticate(new Uri(serviceIndex), new Uri(url)));
}
