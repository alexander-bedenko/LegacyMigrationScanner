using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using LegacyMigrationScanner.Core.Analyzers;
using LegacyMigrationScanner.Core.Deep;
using LegacyMigrationScanner.Tests.Infrastructure;

namespace LegacyMigrationScanner.Tests.Analyzers;

public class SystemWebTypeListTests
{
    [Fact]
    public void EmbeddedList_MatchesNet48ReferenceAssemblies()
    {
        var expected = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var dll in Directory.EnumerateFiles(TestHelpers.Net48ReferenceAssemblies, "*.dll"))
        {
            using var pe = new PEReader(File.OpenRead(dll));
            if (!pe.HasMetadata)
            {
                continue;
            }

            var md = pe.GetMetadataReader();
            foreach (var handle in md.TypeDefinitions)
            {
                var type = md.GetTypeDefinition(handle);
                if (md.GetString(type.Namespace) == "System.Web"
                    && (type.Attributes & TypeAttributes.VisibilityMask) == TypeAttributes.Public)
                {
                    var name = md.GetString(type.Name);
                    expected.Add(name.Split('`')[0]);
                }
            }
        }

        Assert.Equal(expected, new SortedSet<string>(CodeAnalyzer.SystemWebTypes, StringComparer.Ordinal));
        // AspNetHostingPermission* are only forwarded to the System.Security.Permissions package: not in the framework itself.
        Assert.Equal(
            expected.Where(t => !t.StartsWith("AspNetHostingPermission", StringComparison.Ordinal))
                .Where(t => ModernApiCatalog.Current.ContainsType("System.Web." + t)),
            CodeAnalyzer.ModernSystemWebTypes.Order(StringComparer.Ordinal));
    }
}
