using System.Text.RegularExpressions;
using LegacyMigrationScanner.Core.Model;

namespace LegacyMigrationScanner.Core.Analyzers;

/// <summary>
/// Tells whether a solution uses .NET Remoting or separate AppDomains, the only reasons for a
/// <see cref="MarshalByRefObject"/> base class to block a migration: the type itself still exists on modern .NET.
/// </summary>
internal static partial class RemotingUsage
{
    /// <summary>Looks at every project, because the host is often not the project that declares the remote class.</summary>
    public static bool IsIn(IEnumerable<ProjectInfo> projects) =>
        projects.Any(p => p.SourceFiles.Any(f => Matches(f, InCode())) || p.ConfigFiles.Any(f => Matches(f, InConfig())));

    internal static bool IsInCode(string source) => InCode().IsMatch(source);

    // Plain text on purpose: a match in a comment only keeps the finding. Remoting.Messaging alone (CallContext,
    // AsyncResult) works without remoting.
    [GeneratedRegex(@"\bSystem\.Runtime\.Remoting\b(?!\.Messaging)|\bRemotingConfiguration\b|\bRemotingServices\b|\bActivator\.GetObject\b|\bAppDomain\.CreateDomain\b|\bCreateInstance(From)?AndUnwrap\b")]
    private static partial Regex InCode();

    [GeneratedRegex(@"<system\.runtime\.remoting\b")]
    private static partial Regex InConfig();

    private static bool Matches(string file, Regex pattern)
    {
        try
        {
            return pattern.IsMatch(File.ReadAllText(file));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
