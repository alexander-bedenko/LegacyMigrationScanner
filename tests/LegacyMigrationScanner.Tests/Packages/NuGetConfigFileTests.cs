using System.Xml.Linq;
using LegacyMigrationScanner.Core.Packages.NuGet;

namespace LegacyMigrationScanner.Tests.Packages;

public class NuGetConfigFileTests
{
    private const string Secret = "s3cr3t-pat";

    private static NuGetConfigResult Parse(string xml, params (string Name, string Value)[] environment)
    {
        var env = environment.ToDictionary(e => e.Name, e => e.Value, StringComparer.Ordinal);
        return NuGetConfigFile.Parse(XDocument.Parse(xml), name => env.GetValueOrDefault(name));
    }

    [Fact]
    public void Sources_HonorClearRemoveAndDisabled()
    {
        var result = Parse("""
            <configuration>
              <packageSources>
                <add key="machine-wide" value="https://corp.test/old/index.json" />
                <clear />
                <add key="nuget.org" value="https://api.nuget.org/v3/index.json" protocolVersion="3" />
                <add key="Contoso" value="https://pkgs.contoso.test/_packaging/feed/nuget/v3/index.json" />
                <add key="Off" value="https://off.test/v3/index.json" />
                <add key="Gone" value="https://gone.test/v3/index.json" />
                <remove key="Gone" />
              </packageSources>
              <disabledPackageSources><add key="Off" value="true" /></disabledPackageSources>
            </configuration>
            """);

        Assert.Equal(["nuget.org", "Contoso"], result.Sources.Select(s => s.Name));
        Assert.All(result.Sources, s => Assert.Null(s.Credential));
        Assert.Empty(result.Warnings);
    }

    [Theory]
    [InlineData(@"C:\LocalPackages", "only http(s) feeds")]
    [InlineData("https://legacy.test/nuget", "only NuGet V3 feeds")]
    [InlineData("https://user:pass@feed.test/v3/index.json", "credentials in the URL")]
    public void UnsupportedSources_AreSkippedWithWarning(string value, string expected)
    {
        var result = Parse($"""<configuration><packageSources><add key="x" value="{value}" /></packageSources></configuration>""");

        Assert.Empty(result.Sources);
        Assert.Contains(expected, Assert.Single(result.Warnings), StringComparison.Ordinal);
        Assert.DoesNotContain("pass", result.Warnings[0].Replace("password", "", StringComparison.Ordinal), StringComparison.Ordinal);
    }

    private const string ContosoWithCredentials = """
        <configuration>
          <packageSources><add key="Contoso Feed" value="https://pkgs.contoso.test/v3/index.json" /></packageSources>
          <packageSourceCredentials>
            <Contoso_x0020_Feed>
              <add key="Username" value="build" />
              <add key="ClearTextPassword" value="%CONTOSO_PAT%" />
            </Contoso_x0020_Feed>
          </packageSourceCredentials>
        </configuration>
        """;

    [Fact]
    public void ClearTextPassword_ExpandsEnvironmentVariables_AndDecodesSectionName()
    {
        var credential = Assert.Single(Parse(ContosoWithCredentials, ("CONTOSO_PAT", Secret)).Sources).Credential;

        Assert.NotNull(credential);
        Assert.Equal("build", credential.Username);
        Assert.Equal(Secret, credential.Password);
        Assert.Equal("build:***", credential.ToString());
    }

    [Fact]
    public void MissingEnvironmentVariable_DropsCredential_WithWarning()
    {
        var result = Parse(ContosoWithCredentials);

        Assert.Null(Assert.Single(result.Sources).Credential);
        Assert.Contains("CONTOSO_PAT", Assert.Single(result.Warnings), StringComparison.Ordinal);
    }

    [Fact]
    public void EnvironmentCredential_OverridesFile()
    {
        var result = Parse(ContosoWithCredentials,
            ("CONTOSO_PAT", "from-file"),
            ("NuGetPackageSourceCredentials_Contoso Feed", $"Username=ci;Password={Secret}"));

        var credential = Assert.Single(result.Sources).Credential!;
        Assert.Equal(("ci", Secret), (credential.Username, credential.Password));
    }

    [Fact]
    public void EncryptedPassword_IsNotSupported_WithWarning()
    {
        var result = Parse("""
            <configuration>
              <packageSources><add key="Contoso" value="https://pkgs.contoso.test/v3/index.json" /></packageSources>
              <packageSourceCredentials><Contoso>
                <add key="Username" value="build" /><add key="Password" value="AQAAANCMnd8BFdERjHoAwE" />
              </Contoso></packageSourceCredentials>
            </configuration>
            """);

        Assert.Null(Assert.Single(result.Sources).Credential);
        Assert.Contains("encrypted passwords are not supported", Assert.Single(result.Warnings), StringComparison.Ordinal);
        Assert.DoesNotContain("AQAAANCMnd8BFdERjHoAwE", result.Warnings[0], StringComparison.Ordinal);
    }

    [Fact]
    public void CredentialsForPlainHttpFeed_AreIgnored()
    {
        var result = Parse($"""
            <configuration>
              <packageSources><add key="Lan" value="http://nuget.lan/v3/index.json" /></packageSources>
              <packageSourceCredentials><Lan><add key="Username" value="u" /><add key="ClearTextPassword" value="{Secret}" /></Lan></packageSourceCredentials>
            </configuration>
            """);

        Assert.Null(Assert.Single(result.Sources).Credential);
        Assert.Contains("not https", Assert.Single(result.Warnings), StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, result.Warnings[0], StringComparison.Ordinal);
    }

    [Fact]
    public void Load_MalformedFile_ThrowsInvalidData()
    {
        var path = Path.Combine(Path.GetTempPath(), "lms-bad-" + Guid.NewGuid().ToString("N") + ".config");
        File.WriteAllText(path, "<configuration>");
        try
        {
            Assert.Throws<InvalidDataException>(() => NuGetConfigFile.Load(path, _ => null));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
