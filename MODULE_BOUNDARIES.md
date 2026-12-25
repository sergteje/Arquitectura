# Module Boundaries

These rules are enforced by the compiler (project references) and by
the architecture tests in `Arquitectura.Tests/Architecture`. A change that violates them must be
rejected.

## Allowed dependencies

```
Arquitectura.Host
  → Modules.*.Contracts.*            (DTOs, commands, queries)
  → Modules.*.Api                     (only the XEndpoints composition type)
  → Modules.*.Infrastructure          (only XModuleExtensions and the Weather scheduler contract)
  → BuildingBlocks.*
  → Arquitectura.ServiceDefaults

Modules.X
  → BuildingBlocks.Abstractions

Modules.X.Infrastructure
  → Modules.X
  → BuildingBlocks.Abstractions
  → BuildingBlocks.Infrastructure

Modules.X.Api
  → Modules.X.Contracts.*            (only contract types of its own module)
  → BuildingBlocks.Abstractions
  → BuildingBlocks.AspNetCore

BuildingBlocks.Infrastructure
  → BuildingBlocks.Abstractions

BuildingBlocks.AspNetCore
  → BuildingBlocks.Abstractions

BuildingBlocks.Abstractions
  → (nothing but ResulTus)
```

## Forbidden dependencies

- A module **must not** reference another `Modules.Y` assembly (directly or transitively through
  another module). This includes its `Api` project.
- A module's `Api` project may reference only its own module, `BuildingBlocks.Abstractions` and
  `BuildingBlocks.AspNetCore`; its use of its own module is limited to types under
  `Modules.X.Contracts.*`. It must not reference any other module or a module's internal types.
- A module **must not** reference `Arquitectura.Host`, `Arquitectura.Api`, or any legacy
  `Arquitectura.*` project.
- `BuildingBlocks.*` **must not** reference a module or a legacy project.
- `Modules.X.Domain` and `Modules.X.Features` are internal to the module. Only `Modules.X.Contracts`
  may be used by the Host outside the explicitly allowed composition entry points.
- No shared domain entities. If two modules need the same concept, each owns its own type and the
  contract exposes its own DTO.
- No circular project references.

## Cross-module communication

Only two mechanisms are allowed:

1. **Contracts**: `Modules.A.Contracts` types consumed by the Host. Direct project references from one module to another are forbidden; cross-module collaboration must use shared abstractions or an explicitly designed contract boundary.
2. **BuildingBlocks abstractions**: `ICurrentUser`, `IDistributedCacheService`, `IDbConnectionFactory`,
   `IUnitOfWork`, the mediator contracts.

A module never calls another module's handler, repository or service directly.

Validation belongs to this boundary as well: module validators derive from
`ResulTus.Contracts.ContractValidator<T>` (package dependency, not a project reference) and each
module's `Infrastructure` registers them explicitly from its `AddXModule` extension. The Host and
`BuildingBlocks.Infrastructure` carry `ResulTus.Contracts.Mediator` and the shared registration/logging
bridge; see `ADR/README.md` (ADR-010) and `odd/tasks/contracts-migration.md`.

## Composition

The Host is the only composition root. It calls the module DI extensions and maps the module endpoints:

```csharp
builder.Services.AddAuthModule(builder.Configuration);
builder.Services.AddWeatherModule(builder.Configuration);
builder.Services.AddDataTableModule(builder.Configuration);

app.MapAuthEndpoints();
app.MapWeatherEndpoints();
app.MapDataTableEndpoints();
```

Only the exact composition types `Modules.X.Api.XEndpoints` and
`Modules.X.Infrastructure.DependencyInjection.XModuleExtensions`, including the Weather job registration,
are exposed to Host in addition to the module contracts. The existing
`Modules.Weather.Infrastructure.Jobs.IJobScheduler` interface is a specific composition contract for scheduling
recurring jobs; neither its implementation nor other job types are exposed.

## Enforcement

`ProjectReferenceBoundaryTests` automatically discovers every module and BuildingBlocks project, plus
Host, and validates the project dependency matrix above. `ModuleBoundaryTests` loads each discovered
assembly by name (missing assemblies fail the test) and verifies the actual compiled references with the
same rules, including all module infrastructure projects and previously unknown modules. It uses
NetArchTest to check actual type dependencies from Host and API against the types in every module assembly.
The checks reject use of concrete handlers, services, repositories and other implementation details even
where the required project reference to contracts/composition is legal.

`ValidationPackageBoundaryTests` additionally fails if any project, central package file or source
file reintroduces FluentValidation (`FluentValidation`, `FluentValidation.DependencyInjectionExtensions`
or `ResulTus.Validation.FluentValidation`), or if an output assembly carries `FluentValidation*.dll`.

The ResulTus Mediator generator intentionally creates concrete handler references in its exact generated
`ResulTus.Mediator.Generated.GeneratedMediator` type and nested wrappers (and a generated DI extension
in the Microsoft namespace). Only those generated composition types are exempt from the Host type rule. The tests also check that
NetArchTest scans every named top-level application type, so new application namespaces cannot be silently
excluded. Handwritten Host code, including the global `Program` and its compiler-generated closures/state
machines, is checked.
Negative compiled fixtures exercise Host-to-infrastructure/handler, API-to-own-internals and cross-module
references, and positive fixtures exercise contract and composition dependencies.
