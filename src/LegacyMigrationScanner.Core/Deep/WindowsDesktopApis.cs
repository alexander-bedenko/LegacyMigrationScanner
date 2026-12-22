using LegacyMigrationScanner.Core.Model;

namespace LegacyMigrationScanner.Core.Deep;

/// <summary>
/// WinForms and WPF exist on modern .NET, but only in the Windows desktop framework. The tool runtime does not include
/// it, so without <c>--target netX.0-windows</c> nothing can be said about these types.
/// </summary>
internal static class WindowsDesktopApis
{
    private static readonly HashSet<string> Assemblies = new(StringComparer.OrdinalIgnoreCase)
    {
        "System.Windows.Forms", "System.Windows.Forms.DataVisualization", "WindowsFormsIntegration", "PresentationCore",
        "PresentationFramework", "WindowsBase", "System.Xaml", "System.Windows.Controls.Ribbon", "ReachFramework",
        "UIAutomationClient", "UIAutomationProvider", "UIAutomationTypes",
    };

    public static bool IsDesktopAssembly(string? assemblyName) => assemblyName is not null && Assemblies.Contains(assemblyName);

    public static bool IsUsedBy(ProjectInfo project) =>
        project.Kind is ProjectKind.WinForms or ProjectKind.Wpf
        || project.AssemblyReferences.Any(r => r is "System.Windows.Forms" or "PresentationFramework");
}
