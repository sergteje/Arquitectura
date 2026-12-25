# Module Boundaries

These rules are enforced by the compiler (project references) and by
`Arquitectura.Tests/Architecture/ModuleBoundaryTests.cs`. A change that violates them must be
rejected.

## Allowed dependencies

```
Arquitectura.Host
  → Modules.*.Contracts.*            (DTOs, commands, queries)
  → Modules.*.Api                    (only the MapXEndpoints extension)
  → Modules.*.Infrastructure         (only the AddXModule DI extension)
  → BuildingBlocks.*
  → Arquitectura.ServiceDefaults

Modules.X
  → BuildingBlocks.Abstractions

Modules.X.Infrastructure
  → Modules.X
  → BuildingBlocks.Abstractions
  → BuildingBlocks.Infrastructure

Modules.X.Api
  → Modules.X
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
  `BuildingBlocks.AspNetCore`; it must not reference another module's `Api`, `Contracts` internals,
  `Domain`, `Features` or `Persistence`.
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

A module's `AddXModule` and `MapXEndpoints` are the infrastructure/transport composition entry points. The existing Weather job registration extension is also a composition entry point; this does not permit access to repositories or handlers.

## Enforcement

The architecture test verifies, at the assembly level:

- `Modules.Auth` references no `Modules.Weather` / `Modules.DataTable`;
- `Modules.Weather` references no `Modules.Auth` / `Modules.DataTable`;
- `Modules.DataTable` references no `Modules.Auth` / `Modules.Weather`;
- the same three checks for `Modules.*.Api`;
- `BuildingBlocks.Abstractions`, `BuildingBlocks.AspNetCore` and `BuildingBlocks.Infrastructure`
  reference no module and no legacy project.

`ValidationPackageBoundaryTests` additionally fails if any project, central package file or source
file reintroduces FluentValidation (`FluentValidation`, `FluentValidation.DependencyInjectionExtensions`
or `ResulTus.Validation.FluentValidation`), or if an output assembly carries `FluentValidation*.dll`.

`ProjectReferenceBoundaryTests` automatically discovers all module and BuildingBlocks projects and validates the exact project dependency matrix above, including infrastructure projects and previously unknown module names. New layer types must be explicitly permitted rather than silently bypassing the rules. Negative cases exercise the same policy used for actual projects.

The assembly checks complement the project matrix. Host-level type usage, including the existing Weather job composition entry point, still requires a source/semantic boundary check beyond project references.
