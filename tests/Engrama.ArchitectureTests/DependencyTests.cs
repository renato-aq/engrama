using System.Reflection;
using Xunit;

namespace Engrama.ArchitectureTests;

/// <summary>
/// Enforces the dependency rules of ADR-004.
/// </summary>
public class DependencyTests
{
    [Fact]
    public void Core_depends_only_on_the_base_class_library()
    {
        // Allow new dependencies here deliberately: the core must stay free of infrastructure.
        var forbidden = ReferencesOf("Engrama.Core")
            .Where(name => !name.StartsWith("System.", StringComparison.Ordinal));

        Assert.Empty(forbidden);
    }

    [Fact]
    public void Infrastructure_depends_on_no_engrama_project_other_than_core()
    {
        var forbidden = ReferencesOf("Engrama.Infrastructure")
            .Where(name => name.StartsWith("Engrama.", StringComparison.Ordinal) && name != "Engrama.Core");

        Assert.Empty(forbidden);
    }

    private static IEnumerable<string> ReferencesOf(string assemblyName) =>
        Assembly.Load(assemblyName).GetReferencedAssemblies().Select(reference => reference.Name!);
}
