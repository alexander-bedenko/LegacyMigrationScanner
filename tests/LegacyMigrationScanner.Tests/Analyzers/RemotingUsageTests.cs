using LegacyMigrationScanner.Core.Analyzers;
using LegacyMigrationScanner.Core.Loading;
using LegacyMigrationScanner.Core.Model;
using LegacyMigrationScanner.Tests.Infrastructure;

namespace LegacyMigrationScanner.Tests.Analyzers;

public sealed class RemotingUsageTests : IDisposable
{
    private const string RemoteClass = "public class Identity : System.MarshalByRefObject { }";

    private readonly string _dir = TestHelpers.CreateTempDirectory();

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private ProjectInfo Project(string name, string source, string? appConfig = null)
    {
        var dir = Directory.CreateDirectory(Path.Combine(_dir, name)).FullName;
        File.WriteAllText(Path.Combine(dir, "Code.cs"), source);
        if (appConfig is not null)
        {
            File.WriteAllText(Path.Combine(dir, "App.config"), appConfig);
        }

        var path = Path.Combine(dir, name + ".csproj");
        File.WriteAllText(path, """
            <Project ToolsVersion="15.0" xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
              <PropertyGroup><TargetFrameworkVersion>v4.8</TargetFrameworkVersion></PropertyGroup>
              <ItemGroup><Compile Include="Code.cs" /><None Include="App.config" /></ItemGroup>
            </Project>
            """);
        return ProjectParser.Parse(path);
    }

    /// <summary>Whether the class in the first project is reported, given the whole solution.</summary>
    private bool IsReported(params ProjectInfo[] solution) =>
        new CodeAnalyzer().Analyze(solution[0], new AnalysisContext(_dir, TestHelpers.Rules, projects: solution))
            .Any(f => f.RuleId == "LMS300");

    [Fact]
    public void MarshalByRefObject_WithoutRemoting_IsNotReported() =>
        Assert.False(IsReported(Project("Lib", RemoteClass), Project("App", "class Program { }")));

    [Fact]
    public void MarshalByRefObject_IsReported_WhenAnotherProjectCreatesAppDomains() =>
        Assert.True(IsReported(Project("Lib", RemoteClass), Project("Host", "class H { object o = AppDomain.CreateDomain(\"x\"); }")));

    [Fact]
    public void MarshalByRefObject_IsReported_WhenRemotingIsOnlyConfigured() =>
        Assert.True(IsReported(
            Project("Lib", RemoteClass),
            Project("Host", "class H { }", "<configuration><system.runtime.remoting><application /></system.runtime.remoting></configuration>")));

    [Theory]
    [InlineData("using System.Runtime.Remoting.Channels.Tcp;", true)]
    [InlineData("var o = Activator.GetObject(typeof(IFoo), url);", true)]
    [InlineData("var o = domain.CreateInstanceFromAndUnwrap(path, type);", true)]
    [InlineData("using System.Runtime.Remoting.Messaging;", false)]
    [InlineData("var o = Activator.CreateInstance(type);", false)]
    public void Code_IsRecognized(string source, bool expected) =>
        Assert.Equal(expected, RemotingUsage.IsInCode(source));
}
