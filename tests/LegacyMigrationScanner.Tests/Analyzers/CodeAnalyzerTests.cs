using LegacyMigrationScanner.Core.Analyzers;
using LegacyMigrationScanner.Core.Model;
using LegacyMigrationScanner.Tests.Infrastructure;

namespace LegacyMigrationScanner.Tests.Analyzers;

public class CodeAnalyzerTests
{
    private static List<Finding> Analyze(string source) =>
        CodeAnalyzer.AnalyzeSource(source, "P", "File.cs", TestHelpers.Context()).ToList();

    [Fact]
    public void HttpContextCurrent_IsCountedPerOccurrence_WithFirstLine()
    {
        var findings = Analyze("""
            using System.Web;
            class C
            {
                void M()
                {
                    var a = HttpContext.Current.User;
                    var b = HttpContext.Current.Session["x"];
                }
            }
            """);

        var hit = Assert.Single(findings, f => f.RuleId == "LMS113");
        Assert.Equal(2, hit.Count);
        Assert.Equal(6, hit.Line);
        Assert.Equal(Severity.Critical, hit.Severity);
    }

    [Fact]
    public void FullyQualifiedSystemWeb_IsDetectedWithoutUsing()
    {
        var findings = Analyze("""
            class C
            {
                string M() => System.Web.HttpContext.Current.Request.UserHostAddress;
            }
            """);

        Assert.Contains(findings, f => f.RuleId == "LMS110");
        Assert.Contains(findings, f => f.RuleId == "LMS113");
    }

    [Theory]
    [InlineData("using System.Web.Http;", "LMS111")]
    [InlineData("using System.Web.Mvc;", "LMS112")]
    [InlineData("using System.Web.UI;", "LMS110")]
    [InlineData("using Microsoft.Owin;", "LMS114")]
    [InlineData("using System.Runtime.Remoting.Channels;", "LMS300")]
    [InlineData("using System.Data.Entity;", "LMS402")]
    [InlineData("using System.EnterpriseServices;", "LMS305")]
    public void UsingDirective_MapsToRule(string usingLine, string expectedRule)
    {
        var findings = Analyze(usingLine + "\nclass C {}");

        var finding = Assert.Single(findings);
        Assert.Equal(expectedRule, finding.RuleId);
    }

    [Fact]
    public void SystemWebPrefix_DoesNotMatchSimilarNamespace()
    {
        Assert.Empty(Analyze("using System.WebSockets;\nusing Microsoft.Owinish;\nclass C {}"));
    }

    [Fact]
    public void StringsAndComments_AreIgnored()
    {
        Assert.Empty(Analyze("""
            // HttpContext.Current and System.Web are mentioned here
            class C { string S = "HttpContext.Current System.Web.Http"; }
            """));
    }

    [Fact]
    public void WcfConstructs_AreDetected()
    {
        var findings = Analyze("""
            using System.ServiceModel;
            [ServiceContract] interface IA { [OperationContract] void M(); }
            [ServiceContractAttribute] interface IB { }
            class Client : ClientBase<IA> { }
            class Host { void Run() { var h = new ServiceHost(typeof(object)); var f = new ChannelFactory<IA>(); } }
            """);

        // IA is wrapped by a ClientBase<IA> proxy in this file: client side, covered by LMS211 only.
        var contracts = Assert.Single(findings, f => f.RuleId == "LMS210");
        Assert.Equal(1, contracts.Count);
        Assert.Equal("IB", contracts.Detail);
        Assert.Equal(2, Assert.Single(findings, f => f.RuleId == "LMS211").Count);
        Assert.Single(findings, f => f.RuleId == "LMS212");
    }

    private static List<Finding> AnalyzeProject(params (string File, string Text)[] files) =>
        CodeAnalyzer.AnalyzeSources(files, "P", TestHelpers.Context()).ToList();

    [Fact]
    public void ContractProxiedInAnotherFile_IsClientSide()
    {
        var findings = AnalyzeProject(
            ("Contracts/IBillingService.cs", "[System.ServiceModel.ServiceContract] public interface IBillingService { }"),
            ("Clients/BillingClient.cs", "public class BillingClient : System.ServiceModel.ClientBase<IBillingService>, IBillingService { }"));

        Assert.DoesNotContain(findings, f => f.RuleId == "LMS210");
        Assert.Equal("Clients/BillingClient.cs", Assert.Single(findings, f => f.RuleId == "LMS211").File);
    }

    [Fact]
    public void ContractImplementedByAService_StaysServerSide_EvenWhenAlsoProxied()
    {
        var findings = AnalyzeProject(
            ("IOrderService.cs", "[System.ServiceModel.ServiceContract] public interface IOrderService { }"),
            ("OrderService.cs", "public class OrderService : IOrderService { }"),
            ("OrderClient.cs", "public class OrderClient : System.ServiceModel.ClientBase<IOrderService>, IOrderService { }"));

        var contract = Assert.Single(findings, f => f.RuleId == "LMS210");
        Assert.Equal("IOrderService.cs", contract.File);
        Assert.Equal("IOrderService", contract.Detail);
    }

    [Fact]
    public void ContractsAreClassifiedPerContract_AcrossFiles()
    {
        var findings = AnalyzeProject(
            ("Contracts.cs", """
                using System.ServiceModel;
                [ServiceContract] public interface IUsed { }
                [ServiceContract] public interface IServed { }
                """),
            ("Proxy.cs", "class UsedClient : System.ServiceModel.ClientBase<IUsed> { }"),
            ("Host.cs", "class Served : IServed { }"));

        Assert.Equal("IServed", Assert.Single(findings, f => f.RuleId == "LMS210").Detail);
    }

    [Fact]
    public void ContractWithChannelFactoryOnly_StaysServerSide()
    {
        var findings = Analyze("""
            using System.ServiceModel;
            [ServiceContract] interface IA { }
            class Caller { void M() { var f = new ChannelFactory<IA>(); } }
            """);

        Assert.Equal("IA", Assert.Single(findings, f => f.RuleId == "LMS210").Detail);
    }

    [Theory]
    [InlineData("System.ServiceModel")]
    [InlineData("Microsoft.Tools.ServiceModel.Svcutil")]
    public void SvcutilGeneratedContract_IsClientSide(string generator)
    {
        var findings = Analyze($$"""
            [System.CodeDom.Compiler.GeneratedCodeAttribute("{{generator}}", "4.0.0.0")]
            [System.ServiceModel.ServiceContractAttribute(ConfigurationName = "Billing.IBillingService")]
            public interface IBillingService { }
            """);

        Assert.DoesNotContain(findings, f => f.RuleId == "LMS210");
    }

    [Theory]
    [InlineData(@"Service References\Billing\Reference.cs")]
    [InlineData("Connected Services/Billing/Reference.cs")]
    public void ContractInServiceReferenceFolder_IsClientSide(string file)
    {
        var findings = CodeAnalyzer.AnalyzeSource(
            "[System.ServiceModel.ServiceContract] public interface IBillingService { }", "P", file, TestHelpers.Context()).ToList();

        Assert.DoesNotContain(findings, f => f.RuleId == "LMS210");
    }

    [Theory]
    [InlineData("using System.Web;\nclass C { string M(string s) => HttpUtility.HtmlEncode(s); }")]
    [InlineData("using System.Web;\nclass C { }")]
    [InlineData("using static System.Web.HttpUtility;\nclass C { string M(string s) => UrlEncode(s); }")]
    [InlineData("class C { string M(string s) => System.Web.HttpUtility.UrlEncode(s); }")]
    public void SystemWeb_OnlyHttpUtility_IsNotABlocker(string source)
    {
        Assert.DoesNotContain(Analyze(source), f => f.RuleId == "LMS110");
    }

    [Theory]
    [InlineData("using System.Web;\nclass C { HttpCookie Cookie; string M(string s) => HttpUtility.HtmlEncode(s); }")]
    [InlineData("using System.Web;\nclass C { void M(HttpContextBase context) { } }")]
    [InlineData("using System.Web;\n[AspNetHostingPermission(System.Security.Permissions.SecurityAction.Demand)] class C { }")]
    [InlineData("class C { object M() => System.Web.HttpRuntime.Cache; }")]
    [InlineData("using System.Web.Security;\nclass C { }")]
    public void SystemWeb_LegacyTypes_AreReported(string source)
    {
        var finding = Assert.Single(Analyze(source), f => f.RuleId == "LMS110");
        Assert.Equal(1, finding.Count);
    }

    [Fact]
    public void SystemWebUsing_IsReportedOnItsLine()
    {
        var finding = Assert.Single(Analyze("using System;\nusing System.Web;\nclass C { HttpRequest R; }"), f => f.RuleId == "LMS110");

        Assert.Equal(2, finding.Line);
        Assert.Equal("System.Web", finding.Detail);
    }

    [Fact]
    public void PlatformApis_AreDetected()
    {
        var findings = Analyze("""
            using Microsoft.Win32;
            class C : System.Web.IHttpModule
            {
                void M()
                {
                    var d = System.AppDomain.CreateDomain("x");
                    var f = new System.Runtime.Serialization.Formatters.Binary.BinaryFormatter();
                    var k = Registry.CurrentUser;
                    var s = System.Configuration.ConfigurationManager.AppSettings["a"];
                }
            }
            """);

        var ids = findings.Select(f => f.RuleId).Distinct().ToList();
        foreach (var expected in new[] { "LMS102", "LMS301", "LMS302", "LMS304", "LMS306" })
        {
            Assert.Contains(expected, ids);
        }
    }

    [Fact]
    public void NamespaceRule_IsCountedOncePerFile()
    {
        var findings = Analyze("""
            using System.Web;
            class C { System.Web.HttpRequest R; System.Web.HttpResponse S; }
            """);

        Assert.Equal(1, Assert.Single(findings, f => f.RuleId == "LMS110").Count);
    }
}
