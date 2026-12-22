# ResulTus.Mediator migration

Objective. Replace the first-party reflection-based mediator in `BuildingBlocks` with
`ResulTus.Mediator` `1.8.0` and `ResulTus.Mediator.SourceGenerators` `1.8.0`, keeping the existing
`Result<TResponse, RequestError>` pipeline, behavior order and HTTP behavior unchanged.
Branch `refactor/resul-tus-mediator`, base `master` @ `8921cc9`.
Runner: `dotnet test Arquitectura.Tests/Arquitectura.Tests.csproj -c Release`.

## Specs

- **S1 - Packages and composition root.** Add central `ResulTus.Mediator` and
  `ResulTus.Mediator.SourceGenerators` `1.8.0`. The generator runs in `Arquitectura.Host` as the
  composition root and covers public handlers in module assemblies plus public behaviors in
  `BuildingBlocks.Infrastructure`. The custom `Mediator` implementation, `RequestHandlerWrapper` and
  assembly-scanning `AddRequestHandlersFromAssembly` are removed; module DI extensions no longer scan
  handlers. `AddResulTusMediator()` registers the generated mediator; `ISender` stays as a thin
  adapter over `ResulTus.Mediator.IMediator` so endpoints and existing contracts do not change.
- **S2 - Contracts and behaviors.** `BuildingBlocks.Abstractions.Mediator.IRequest<TResponse>` maps
  to `ResulTus.Mediator.IRequest<Result<TResponse, RequestError>>`; `IRequestHandler` and
  `IPipelineBehavior` inherit the matching `ResulTus.Mediator` interfaces. Handlers return
  `ValueTask<Result<TResponse, RequestError>>`. The five pipeline behaviors stay open generic over
  `(TRequest, TResponse)` and close through the wrapped `Result<TResponse, RequestError>` response
  template, with explicit `[PipelineBehavior(order)]`: diagnostics `0`, validation `10`, logging
  `20`, resilience `30`, cache invalidation `40`. Validation short-circuit, retries, failure alerts,
  diagnostics and cache invalidation keep their existing behavior.
- **S3 - Verification and docs.** Release build is warning-free, the full Arquitectura test suite
  stays green, behavior tests run against the new delegate signature, architecture tests use a
  surviving infrastructure anchor, generated dispatch uses no reflection, and docs
  (`README.md`, `AGENTS.md`, `ARCHITECTURE.md`) describe `ResulTus.Mediator` instead of the
  first-party mediator.

## Tasks

| ID | Specs | Route | Status | Evidence |
| --- | --- | --- | --- | --- |
| T1 | S1 | inline | done | `ResulTus.Mediator`/`ResulTus.Mediator.SourceGenerators` 1.8.0 central; generator in Host; deleted custom `Mediator`/`RequestHandlerWrapper` and `AddRequestHandlersFromAssembly`; modules stop scanning handlers; `ISender` adapter over generated `IMediator`; 24 handlers / 120 closed behaviors generated |
| T2 | S2 | inline | done | `IRequest`/`IRequestHandler`/`IPipelineBehavior` map to ResulTus mediator with `Result<T, RequestError>`; 24 handlers return `ValueTask`; five behaviors carry `[PipelineBehavior]` orders 0/10/20/30/40 and the tagged delegate; behavior tests updated |
| T3 | S3 | inline | done | README/AGENTS/ARCHITECTURE/ADR-014 updated; architecture anchor updated; Release build 0 warnings/0 errors; full suite 452/452; generated mediator verified 24 handlers, 120 behavior closures, no reflection tokens |

## Log

**L1 - Owner request (2026-12-22, verbatim).** "Pushea la rama abre PR y cuando este en verde merge,
despues espera a que este el paquete publicado, una vez publicado, sigues con la migracion de
Arquitectura" — packages `ResulTus.Mediator` and `ResulTus.Mediator.SourceGenerators` `1.8.0`
published from ResulTus PRs #53/#54.

**L2 - Decisions (2026-12-22).** Keep `ISender` as an adapter over `ResulTus.Mediator.IMediator` so
module endpoints and the `Result<TResponse, RequestError>` contract stay unchanged. Keep
`IRequest<T>`/`ICommand<T>`/`IQuery<T>` and `IRequestHandler<,>` as aliases over the ResulTus
contracts; handlers return `ValueTask<Result<TResponse, RequestError>>`. Run the source generator
only in `Arquitectura.Host` (`PrivateAssets="all"` on the generator reference so test assemblies do
not compile their sample requests into a dispatcher); module assemblies reference
`ResulTus.Mediator` so the composition-root metadata scan sees them. Remove assembly scanning and
the reflection wrapper; register the five behaviors by `[PipelineBehavior]` order
(0/10/20/30/40). Behavior test request types implement `IRequest<T>` because the behaviors are now
constrained to the mediator request contract.

**L3 - Evidence (2026-12-22).** `dotnet build Arquitectura.Cli.slnf -c Release`: 0 warnings /
0 errors. `dotnet test Arquitectura.Tests/Arquitectura.Tests.csproj -c Release --no-build`:
452/452. Emitted generated mediator (Host rebuild with `EmitCompilerGeneratedFiles`): 24 handlers,
120 closed behavior fields, zero banned reflection tokens (`System.Reflection`, `MakeGenericType`,
`Activator`, `GetType(`, `typeof(`, `Assembly.Load`, `GetTypes(`). Tagged behavior order and
generated DI registration verified in the emitted source; existing endpoint tests exercise the
generated pipeline end-to-end.
