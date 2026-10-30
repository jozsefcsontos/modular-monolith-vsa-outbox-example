using Billable.Common.Domain;
using Billable.Common.Events;
using NetArchTest.Rules;

namespace Billable.ArchitectureTests;

/// <summary>The rules that keep modules separable (see "Extracting a module" in the README).</summary>
public sealed class ModuleBoundaryTests
{
    [Theory]
    [MemberData(nameof(Module.Names), MemberType = typeof(Module))]
    public void A_module_uses_other_modules_only_through_their_PublicApi(string name)
    {
        var module = Module.Named(name);
        var references = module.Implementation.GetReferencedAssemblies().Select(a => a.Name).ToHashSet();

        var forbidden = Module.All
            .Where(other => other != module)
            .Select(other => other.Implementation.GetName().Name)
            .Where(references.Contains)
            .ToList();

        Assert.Empty(forbidden);
    }

    [Theory]
    [MemberData(nameof(Module.Names), MemberType = typeof(Module))]
    public void A_PublicApi_is_a_contract_only(string name)
    {
        var references = Module.Named(name).PublicApi.GetReferencedAssemblies().Select(a => a.Name!).ToList();

        var forbidden = references
            .Where(r => Module.All.Any(m => m.Implementation.GetName().Name == r)
                        || r.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal)
                        || r.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal))
            .ToList();

        Assert.Empty(forbidden);
    }

    [Theory]
    [MemberData(nameof(Module.Names), MemberType = typeof(Module))]
    public void The_domain_does_not_depend_on_EF_Core_or_ASP_NET_Core(string name)
    {
        var result = Types.InAssembly(Module.Named(name).Implementation)
            .That().ResideInNamespaceContaining(".Domain")
            .ShouldNot().HaveDependencyOnAny("Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore")
            .GetResult();

        Assert.True(result.IsSuccessful, Failing(result));
    }

    [Theory]
    [MemberData(nameof(Module.Names), MemberType = typeof(Module))]
    public void The_domain_does_not_depend_on_features_or_infrastructure(string name)
    {
        var module = Module.Named(name);
        var result = Types.InAssembly(module.Implementation)
            .That().ResideInNamespaceContaining(".Domain")
            .ShouldNot().HaveDependencyOnAny(
                $"Billable.Modules.{module.Name}.Features",
                $"Billable.Modules.{module.Name}.Infrastructure")
            .GetResult();

        Assert.True(result.IsSuccessful, Failing(result));
    }

    [Fact]
    public void Integration_events_are_declared_in_a_PublicApi()
    {
        var misplaced = Module.All
            .SelectMany(m => m.Types)
            .Where(t => t.IsAssignableTo(typeof(IIntegrationEvent)) && !t.IsAbstract)
            .Select(t => t.FullName)
            .ToList();

        Assert.Empty(misplaced);
    }

    [Fact]
    public void Domain_events_stay_in_their_module_Domain()
    {
        var inPublicApi = Module.All
            .SelectMany(m => m.PublicApi.GetTypes())
            .Where(t => t.IsAssignableTo(typeof(IDomainEvent)));

        var outsideDomain = Module.All
            .SelectMany(m => m.Types)
            .Where(t => t.IsAssignableTo(typeof(IDomainEvent)) && !t.IsAbstract && t.Namespace?.EndsWith(".Domain", StringComparison.Ordinal) != true);

        Assert.Empty(inPublicApi.Concat(outsideDomain).Select(t => t.FullName));
    }

    [Fact]
    public void Domain_events_are_handled_in_the_module_that_raises_them()
    {
        var handlerContracts = new[] { typeof(IDomainEventHandler<>), typeof(IAfterCommitDomainEventHandler<>) };

        var crossing = Module.All
            .SelectMany(m => m.Types)
            .SelectMany(t => t.GetInterfaces()
                .Where(i => i.IsGenericType && handlerContracts.Contains(i.GetGenericTypeDefinition()))
                .Select(i => (Handler: t, Event: i.GenericTypeArguments[0])))
            .Where(x => x.Handler.Assembly != x.Event.Assembly)
            .Select(x => $"{x.Handler.FullName} handles {x.Event.FullName}")
            .ToList();

        Assert.Empty(crossing);
    }

    private static string Failing(NetArchTest.Rules.TestResult result) =>
        "Offending types: " + string.Join(", ", result.FailingTypeNames ?? []);
}
