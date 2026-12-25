using System.Reflection;
using System.Runtime.CompilerServices;
using Mono.Cecil;
using NetArchTest.Rules;
using Xunit;

namespace Arquitectura.Tests.Architecture;

/// <summary>Checks every discovered project and the module types consumed by Host and API.</summary>
public sealed class ModuleBoundaryTests
{
    private const string Host = "Arquitectura.Host";

    private static Assembly[] ProductionAssemblies() =>
        ProjectReferenceBoundaryTests.GetProjectFiles()
            .Select(project => Assembly.Load(new AssemblyName(Path.GetFileNameWithoutExtension(project))))
            .ToArray();

    [Fact]
    public void CompiledAssembliesRespectDependencyBoundaries()
    {
        foreach (var assembly in ProductionAssemblies())
        {
            var source = assembly.GetName().Name!;
            var references = assembly.GetReferencedAssemblies()
                .Select(reference => reference.Name!)
                .Where(name => name.StartsWith("Modules.", StringComparison.Ordinal)
                    || name.StartsWith("BuildingBlocks.", StringComparison.Ordinal)
                    || name.StartsWith("Arquitectura.", StringComparison.Ordinal));

            foreach (var target in references)
                Assert.True(ProjectReferenceBoundaryTests.IsAllowedReference(source, target),
                    $"{source} must not reference {target}");
        }
    }

    [Fact]
    public void HostAndApiConsumeOnlyExposedModuleTypes()
    {
        var assemblies = ProductionAssemblies();
        foreach (var assembly in assemblies)
        {
            var consumer = assembly.GetName().Name!;
            if (consumer != Host && !consumer.EndsWith(".Api", StringComparison.Ordinal))
                continue;

            var scope = Types.InAssembly(assembly).That().MeetCustomRule(new ConsumerCode(consumer));
            var forbidden = ForbiddenModuleTypes(consumer, assemblies);
            Assert.NotEmpty(forbidden);
            var result = scope.ShouldNot().HaveDependencyOnAny(forbidden).GetResult();
            Assert.True(result.IsSuccessful,
                $"{consumer} depends on internal module types: {string.Join(", ", result.FailingTypeNames ?? [])}");
        }
    }

    private static string[] ForbiddenModuleTypes(string consumer, IEnumerable<Assembly> assemblies) =>
        assemblies.Where(assembly => assembly.GetName().Name!.StartsWith("Modules.", StringComparison.Ordinal))
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => !IsCompilerGeneratedType(type) && !CanConsume(consumer, type))
            .Select(type => type.FullName!)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

    private static bool IsCompilerGeneratedType(Type type)
    {
        for (Type? current = type; current is not null; current = current.DeclaringType)
        {
            // Collection-expression helpers can have identical metadata names in different assemblies.
            // Source code cannot name these compiler-internal types.
            if (current.Name.StartsWith("<", StringComparison.Ordinal)
                || current.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false))
                return true;
        }

        return false;
    }

    private static bool CanConsume(string consumer, Type target)
    {
        var targetAssembly = target.Assembly.GetName().Name!;
        if (consumer == targetAssembly)
            return true;

        var module = string.Join(".", targetAssembly.Split('.').Take(2));
        if (targetAssembly == module
            && (target.Namespace == module + ".Contracts"
                || target.Namespace?.StartsWith(module + ".Contracts.", StringComparison.Ordinal) == true))
            return consumer == Host || consumer == module + ".Api";

        if (consumer != Host)
            return false;

        var moduleName = module.Split('.')[1];
        return (targetAssembly == module + ".Api"
                && target.FullName == $"{module}.Api.{moduleName}Endpoints")
            || (targetAssembly == module + ".Infrastructure"
                && target.FullName == $"{module}.Infrastructure.DependencyInjection.{moduleName}ModuleExtensions")
            || (targetAssembly == "Modules.Weather.Infrastructure"
                && target.FullName == "Modules.Weather.Infrastructure.Jobs.IJobScheduler");
    }

    // The source generator emits this exact mediator type (with nested wrappers) in Host
    // and a DI extension under Microsoft.Extensions.DependencyInjection. It deliberately
    // references concrete handlers; application-written types receive no such exemption.
    private sealed class ConsumerCode(string consumer) : ICustomRule
    {
        public bool MeetsRule(TypeDefinition type)
        {
            while (type.DeclaringType is not null)
                type = type.DeclaringType;

            return consumer != Host
                || type.FullName != "ResulTus.Mediator.Generated.GeneratedMediator";
        }
    }

    [Theory]
    [InlineData(typeof(HostInternalDependency), Host, false)]
    [InlineData(typeof(HostFeatureDependency), Host, false)]
    [InlineData(typeof(ApiInternalDependency), "Modules.Auth.Api", false)]
    [InlineData(typeof(ContractDependency), "Modules.Weather.Api", false)]
    [InlineData(typeof(ContractDependency), Host, true)]
    [InlineData(typeof(ContractDependency), "Modules.Auth.Api", true)]
    [InlineData(typeof(CompositionDependency), Host, true)]
    [InlineData(typeof(CompositionDependency), "Modules.Weather.Api", false)]
    public void CompiledDependencyRuleDetectsForbiddenReferences(Type fixture, string consumer, bool allowed)
    {
        var forbidden = ForbiddenModuleTypes(consumer, ProductionAssemblies());
        var scope = Types.InAssembly(typeof(ModuleBoundaryTests).Assembly).That().HaveName(fixture.Name);
        Assert.Equal(fixture, Assert.Single(scope.GetTypes()));

        var result = scope.ShouldNot().HaveDependencyOnAny(forbidden).GetResult();
        Assert.Equal(allowed, result.IsSuccessful);
    }

    private sealed class HostInternalDependency
    {
        public static Type Target => typeof(global::Modules.Weather.Infrastructure.Persistence.WeatherForecastRepository);
    }

    private sealed class HostFeatureDependency
    {
        public static Type Target => typeof(global::Modules.Weather.Features.Weather.Handlers.GetWeatherForecastQueryHandler);
    }

    private sealed class ApiInternalDependency
    {
        public static Type Target => typeof(global::Modules.Auth.Persistence.IUserRepository);
    }

    private sealed class ContractDependency
    {
        public static Type Target => typeof(global::Modules.Auth.Contracts.LoginCommand);
    }

    private sealed class CompositionDependency
    {
        public static Type Target => typeof(global::Modules.Auth.Infrastructure.DependencyInjection.AuthModuleExtensions);
    }
}
