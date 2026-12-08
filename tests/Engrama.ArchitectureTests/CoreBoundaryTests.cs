using System.Text.RegularExpressions;
using ArchUnitNET.Domain;
using ArchUnitNET.Loader;
using ArchUnitNET.xUnitV3;
using Engrama.Core;
using Xunit;
using static ArchUnitNET.Fluent.ArchRuleDefinition;

namespace Engrama.ArchitectureTests;

/// <summary>
/// Enforces the boundaries inside the core that the compiler cannot (ADR-004). Each use case lives in its own
/// namespace, next to its handler; everything else in the core is shared by the use cases.
/// </summary>
public class CoreBoundaryTests
{
    private static readonly System.Reflection.Assembly _core = typeof(Result<>).Assembly;
    private static readonly Architecture _architecture = new ArchLoader().LoadAssemblies(_core).Build();

    private static readonly string[] _useCaseNamespaces =
    [
        .. _core.GetTypes()
            .Where(type => type.Name.EndsWith("Handler", StringComparison.Ordinal))
            .Select(type => type.Namespace!)
            .Distinct()
            .Order(StringComparer.Ordinal),
    ];

    private static string UseCasePattern =>
        $"^({string.Join('|', _useCaseNamespaces.Select(Regex.Escape))})$";

    [Fact]
    public void Every_use_case_has_its_own_namespace()
    {
        Assert.Equal(5, _useCaseNamespaces.Length);
        Assert.All(_useCaseNamespaces, name => Assert.Matches(@"^Engrama\.Core\.\w+\.\w+$", name));
    }

    [Fact]
    public void Entities_do_not_depend_on_use_cases()
    {
        Types().That().DoNotResideInNamespaceMatching(UseCasePattern)
            .Should().NotDependOnAny(Types().That().ResideInNamespaceMatching(UseCasePattern))
            .Check(_architecture);
    }
}
