using System.Reflection;
using Mono.Cecil;
using NetArchTest.Rules;
using Xunit;

namespace Arquitectura.Tests.Architecture;

/// <summary>Checks runtime assembly dependencies and the module types consumed by Host and API.</summary>
public sealed class ModuleBoundaryTests
{
    private const string Host = "Arquitectura.Host";
    private const string CatalogMarker = "ResulTus.SourceGenerators.GenerateErrorCatalogAttribute";

    private static Assembly[] ProductionAssemblies() =>
        ProjectReferenceBoundaryTests.GetProjectFiles()
            // AppHost is an independent orchestration executable, not linked to the test assembly.
            // Its project reference declarations are checked by ProjectReferenceBoundaryTests.
            .Where(project => Path.GetFileNameWithoutExtension(project) != "Arquitectura.AppHost")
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

            var code = new ConsumerCode(consumer);
            var scope = Types.InAssembly(assembly).That().MeetCustomRule(code);
            var forbidden = ForbiddenModuleTypes(consumer, assemblies);
            Assert.NotEmpty(forbidden);
            // NetArchTest compares type names, not assembly identity. Check the sole ambiguous
            // compiler-local marker using actual metadata scope, without resolving references.
            using var module = ModuleDefinition.ReadModule(assembly.Location);
            Assert.Empty(ExternalCatalogMarkerReferences(module));
            var result = scope.ShouldNot().HaveDependencyOnAny(forbidden).GetResult();
            Assert.True(result.IsSuccessful,
                $"{consumer} depends on internal module types: {string.Join(", ", result.FailingTypeNames ?? [])}");

            // NetArchTest implicitly excludes some framework namespaces. Verify that every named
            // application type was scanned without resolving disk-only coverage instrumentation types.
            foreach (var type in assembly.GetTypes().Where(type => type.DeclaringType is null
                && !IsCompilerInternalType(type) && !IsGeneratedHostComposition(consumer, type.FullName)))
                Assert.Contains(type.FullName!, code.ScannedTopLevelNames);
        }
    }

    private static string[] ForbiddenModuleTypes(string consumer, IEnumerable<Assembly> assemblies)
    {
        var all = assemblies.ToArray();
        var caller = all.SingleOrDefault(assembly => string.Equals(assembly.GetName().Name, consumer, StringComparison.Ordinal));
        var local = caller?.GetType(CatalogMarker, throwOnError: false);
        var ownsMarker = local is not null && local.Assembly == caller && IsCatalogMarker(local);

        return all.Where(assembly => assembly.GetName().Name!.StartsWith("Modules.", StringComparison.Ordinal))
            .SelectMany(assembly => assembly.GetTypes())
            // The identical internal marker is generated separately in each compilation.
            // Suppress its ambiguous *name* only when the caller really owns a local definition.
            // External references to that same name are checked independently by metadata scope.
            .Where(type => !IsCompilerInternalType(type) && !(ownsMarker && IsCatalogMarker(type))
                && !CanConsume(consumer, type))
            .Select(type => type.FullName!)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
    }

    private static bool IsCatalogMarker(Type type) =>
        type.FullName == CatalogMarker && type.IsNotPublic && type.IsSealed
        && type.DeclaringType is null && type.BaseType == typeof(Attribute);

    private static string[] ExternalCatalogMarkerReferences(ModuleDefinition module) =>
        module.GetTypeReferences()
            .Where(reference => reference.FullName == CatalogMarker
                && !ReferenceEquals(reference.Scope, module))
            .Select(reference => reference.Scope?.ToString() ?? "<unresolved>")
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();

    [Fact]
    public void HostCatalogMarkerIsOwnedByTheHostCompilation()
    {
        var jobs = typeof(global::Arquitectura.Host.Web.Jobs.JobsErrors);
        var marker = Assert.Single(jobs.CustomAttributes
            .Where(attribute => attribute.AttributeType.FullName == CatalogMarker)).AttributeType;
        Assert.Same(jobs.Assembly, marker.Assembly);
        Assert.True(IsCatalogMarker(marker));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CatalogMarkerNameCollisionDoesNotHideExternalMetadataIdentity(bool useExternal)
    {
        using var module = ModuleDefinition.CreateModule("CatalogMarkerFixture", ModuleKind.Dll);
        var local = new TypeDefinition("ResulTus.SourceGenerators", "GenerateErrorCatalogAttribute",
            Mono.Cecil.TypeAttributes.NotPublic | Mono.Cecil.TypeAttributes.Sealed,
            module.ImportReference(typeof(Attribute)));
        module.Types.Add(local);
        var owner = new TypeDefinition("Fixtures", "Consumer", Mono.Cecil.TypeAttributes.NotPublic,
            module.TypeSystem.Object);
        module.Types.Add(owner);
        owner.Fields.Add(new FieldDefinition("Local", Mono.Cecil.FieldAttributes.Private, local));

        var foreignScope = new AssemblyNameReference("Modules.Weather", new Version(1, 0, 0, 0));
        if (useExternal)
        {
            module.AssemblyReferences.Add(foreignScope);
            var foreign = new TypeReference(local.Namespace, local.Name, module, foreignScope);
            owner.Fields.Add(new FieldDefinition("Foreign", Mono.Cecil.FieldAttributes.Private, foreign));
        }

        // Exercise the actual metadata table, not a string-only fake dependency. Both references
        // have the same full name; the external one remains a TypeRef to the foreign assembly.
        using var bytes = new MemoryStream();
        module.Write(bytes);
        bytes.Position = 0;
        using var reread = ModuleDefinition.ReadModule(bytes);
        Assert.Equal(useExternal ? new[] { foreignScope.FullName } : Array.Empty<string>(),
            ExternalCatalogMarkerReferences(reread));
    }

    private static bool IsCompilerInternalType(Type type)
    {
        for (Type? current = type; current is not null; current = current.DeclaringType)
        {
            // Collection-expression helpers can have identical metadata names in different assemblies.
            // Source code cannot name these compiler-internal types.
            if (current.Name.StartsWith("<", StringComparison.Ordinal))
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

    // The source generator emits these exact composition types in Host. They deliberately
    // reference concrete handlers; application-written types receive no such exemption.
    private static bool IsGeneratedHostComposition(string consumer, string? fullName) =>
        consumer == Host && (fullName is "ResulTus.Mediator.Generated.GeneratedMediator"
            or "Microsoft.Extensions.DependencyInjection.ResulTusMediatorServiceCollectionExtensions");

    private sealed class ConsumerCode(string consumer) : ICustomRule
    {
        public HashSet<string> ScannedTopLevelNames { get; } = new(StringComparer.Ordinal);

        public bool MeetsRule(TypeDefinition type)
        {
            var topLevel = type.DeclaringType is null;
            while (type.DeclaringType is not null)
                type = type.DeclaringType;

            if (IsGeneratedHostComposition(consumer, type.FullName))
                return false;

            if (topLevel)
                ScannedTopLevelNames.Add(type.FullName);

            return true;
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
