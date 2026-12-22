using LegacyMigrationScanner.Core;
using LegacyMigrationScanner.Core.Analyzers;
using LegacyMigrationScanner.Core.Loading;
using LegacyMigrationScanner.Core.Model;
using LegacyMigrationScanner.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace LegacyMigrationScanner.Tests.Deep;

/// <summary>Patterns found by scanning public .NET Framework solutions (eShopModernizing, BlogEngine.NET).</summary>
public sealed class RealCodeRegressionTests : IDisposable
{
    private const string WebGuid = "{349c5851-65df-11da-9384-00065b846f21};{fae04ec0-301f-11d3-bf4b-00c04f79efbc}";

    private readonly string _dir = TestHelpers.CreateTempDirectory();

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string Project(string properties, string[] references, params (string File, string Text)[] files)
    {
        var items = references.Select(r => $"<Reference Include=\"{r}\" />")
            .Concat(files.Select(f => f.File.EndsWith(".cs", StringComparison.Ordinal)
                ? $"<Compile Include=\"{f.File}\" />"
                : $"<Content Include=\"{f.File}\" />"));
        foreach (var (file, text) in files)
        {
            File.WriteAllText(Path.Combine(_dir, file), text);
        }

        var path = Path.Combine(_dir, "App.csproj");
        File.WriteAllText(path, $"""
            <Project ToolsVersion="15.0" xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
              <PropertyGroup><TargetFrameworkVersion>v4.8</TargetFrameworkVersion>{properties}</PropertyGroup>
              <ItemGroup>{string.Concat(items)}</ItemGroup>
            </Project>
            """);
        return path;
    }

    private static async Task<ScanResult> DeepScanAsync(string project)
    {
        await using var services = TestHelpers.BuildServices(o => o.Deep = true);
        return await services.GetRequiredService<IMigrationScanner>().ScanAsync(project);
    }

    [Fact]
    public async Task DesignerFiles_AreNotCountedInDeepMode()
    {
        var project = Project("", ["System.Web"],
            ("Home.aspx.cs", "public partial class Home : System.Web.UI.Page { }"),
            ("Home.aspx.designer.cs", "public partial class Home { protected System.Web.UI.WebControls.TextBox Name; }"));

        var result = await DeepScanAsync(project);

        Assert.Equal("Home.aspx.cs", Assert.Single(result.Findings, f => f.RuleId == "LMS110").File);
    }

    [Fact]
    public async Task WinForms_WithoutWindowsTarget_IsAWarning_NotAMissingApi()
    {
        var project = Project("<OutputType>WinExe</OutputType>", ["System.Windows.Forms", "System.Messaging"],
            ("Main.cs", "class Main : System.Windows.Forms.Form { System.Messaging.MessageQueue queue; }"));

        var result = await DeepScanAsync(project);

        Assert.Equal("System.Messaging.MessageQueue", Assert.Single(result.Findings, f => f.RuleId == "LMS310").Detail);
        Assert.Contains(result.Warnings, w => w.Contains("WinForms/WPF types were not checked in App", StringComparison.Ordinal)
                                              && w.Contains("-windows", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TypesFromMicrosoftPackages_AreNotMissing_ButServiceInstallerIs()
    {
        var project = Project("", ["System.ServiceProcess", "System.DirectoryServices"],
            ("Service.cs", "class Service : System.ServiceProcess.ServiceBase { System.DirectoryServices.DirectoryEntry entry; }"),
            ("Setup.cs", "class Setup { System.ServiceProcess.ServiceInstaller installer; }"));

        var result = await DeepScanAsync(project);

        Assert.Equal("Setup.cs", Assert.Single(result.Findings, f => f.RuleId == "LMS310").File);
    }

    [Theory]
    [InlineData("DataServices", false)] // metadata of an OData service reference
    [InlineData("Runtime", true)]       // Entity Framework model
    public void Edmx_IsReportedOnlyForEntityFramework(string section, bool reported)
    {
        var project = ProjectParser.Parse(Project("", [], ("model.edmx",
            $"<edmx:Edmx xmlns:edmx='http://schemas.microsoft.com/ado/2007/06/edmx'><edmx:{section} /></edmx:Edmx>")));

        var findings = new FileArtifactAnalyzer().Analyze(project, TestHelpers.Context(_dir));

        Assert.Equal(reported, findings.Any(f => f.RuleId == "LMS400"));
    }

    [Fact]
    public void UnreadableEdmx_IsStillReported()
    {
        var project = ProjectParser.Parse(Project("", [], ("model.edmx", "not xml")));

        Assert.Contains(new FileArtifactAnalyzer().Analyze(project, TestHelpers.Context(_dir)), f => f.RuleId == "LMS400");
    }

    [Theory]
    [InlineData("Orders.svc", null, ProjectKind.WcfService)]
    [InlineData("Orders.svc", "Default.aspx", ProjectKind.AspNetWebApplication)]
    [InlineData("Default.aspx", null, ProjectKind.AspNetWebApplication)]
    public void WebProjectWithOnlyServices_IsAWcfService(string first, string? second, ProjectKind expected)
    {
        var files = new[] { first, second }.OfType<string>().Select(f => (f, "")).ToArray();

        Assert.Equal(expected, ProjectParser.Parse(Project($"<ProjectTypeGuids>{WebGuid}</ProjectTypeGuids>", ["System.Web"], files)).Kind);
    }

    [Fact]
    public void WebConfigurationManager_CountsAsConfigurationManager()
    {
        var finding = Assert.Single(
            CodeAnalyzer.AnalyzeSource("class C { string s = WebConfigurationManager.AppSettings[\"a\"]; }", "P", "C.cs", TestHelpers.Context()),
            f => f.RuleId == "LMS306");

        Assert.Equal("AppSettings", finding.Detail);
    }
}
