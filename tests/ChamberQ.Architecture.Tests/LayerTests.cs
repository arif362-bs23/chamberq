using NetArchTest.Rules;

namespace ChamberQ.Architecture.Tests;

/// <summary>Clean Architecture rules (§3 C4 level 3). A violation fails the build in CI.</summary>
public sealed class LayerTests
{
    private const string Domain = "ChamberQ.Domain";
    private const string Application = "ChamberQ.Application";
    private const string Infrastructure = "ChamberQ.Infrastructure";
    private const string Api = "ChamberQ.Api";

    [Fact]
    public void Domain_depends_on_nothing_else_in_the_solution_or_on_frameworks()
    {
        var result = Types.InAssembly(typeof(Domain.Queue.ConsultationSession).Assembly)
            .ShouldNot().HaveDependencyOnAny(Application, Infrastructure, Api, "Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore")
            .GetResult();

        result.IsSuccessful.ShouldBeTrue(Describe(result));
    }

    [Fact]
    public void Application_does_not_depend_on_infrastructure_or_the_web()
    {
        var result = Types.InAssembly(typeof(Application.DependencyInjection).Assembly)
            .ShouldNot().HaveDependencyOnAny(Infrastructure, Api, "Microsoft.AspNetCore")
            .GetResult();

        result.IsSuccessful.ShouldBeTrue(Describe(result));
    }

    [Fact]
    public void Infrastructure_does_not_depend_on_the_api()
    {
        var result = Types.InAssembly(typeof(Infrastructure.DependencyInjection).Assembly)
            .ShouldNot().HaveDependencyOn(Api)
            .GetResult();

        result.IsSuccessful.ShouldBeTrue(Describe(result));
    }

    [Fact]
    public void Domain_entities_do_not_expose_public_setters()
    {
        // State changes go through behaviour methods, so invariants cannot be bypassed.
        var offenders = typeof(Domain.Common.Entity).Assembly.GetTypes()
            .Where(t => t.IsSubclassOf(typeof(Domain.Common.Entity)))
            .SelectMany(t => t.GetProperties().Where(p => p.SetMethod is { IsPublic: true }).Select(p => $"{t.Name}.{p.Name}"))
            .ToList();

        offenders.ShouldBeEmpty();
    }

    private static string Describe(NetArchTest.Rules.TestResult result) =>
        "Violations: " + string.Join(", ", result.FailingTypeNames ?? []);
}
