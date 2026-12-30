# Generated error catalog CI contract (#601)

Objective: use the already-published ResulTus.SourceGenerators 1.10.0 opt-in metadata after #599 to detect inconsistent cross-module error identities, without changing application error behavior. Base: 583b392f2e4e083b8f8b65ee7be2d3d583807f46. Scope: current 21 existing `[ResultErrors]` declarations, one test fixture and this record. No package/lock, HTTP mapping, runtime registry, endpoint, frontend or database change.

## Specs

- S1 — "Eso es actualiza los paquetes en arquitectura y a ver si hay algo que podamos usar de los paquetes en arquitectura"
- S2 — Opt in all existing factory owners without altering their factories; preserve the existing client-safe wire identity/message tests.
- S3 — Read static generated metadata only in CI tests. Require each catalog to be nonempty, ordinally ordered and unique within its owner; shared codes must retain the documented owner/category contract. Do not use reflection or import a module into another module.
- S4 — Keep every normal CI gate and test unchanged. No new dependency or application runtime use.

## Decision: intentional shared identities

| Code | Category | Existing owners | Rationale |
| --- | --- | --- | --- |
| ORGANIZATION_NOT_FOUND | NotFound | LabRequestErrors, LabRequestGridErrors, OrganizationErrors, OrganizationNotificationErrors | The same unavailable organization outcome is reported in several independently owned module boundaries. |
| ORGANIZATION_FORBIDDEN | Forbidden | LabRequestErrors, LabRequestGridErrors, OrganizationErrors, OrganizationNotificationErrors | The same denied organization outcome remains a shared client identity without coupling modules. |
| ORGANIZATION_SCOPE_REQUIRED | Validation | LabRequestErrors, OrganizationErrors, OrganizationNotificationErrors | Missing required organization scope is a common input contract. |
| LAB_OUTBOX_LEASE_LOST | Conflict | LabRequestOutboxErrors, OrganizationNotificationErrors | Both worker boundaries report the same existing lease-conflict identity. |

The test records exact owner membership/categories for these intentional duplicates, not just totals; newly intentional duplicates require a reviewed test/document update. New unique codes need no global count update. When adding a factory owner, opt it in and explicitly add its static projection to the fixture. The catalog is generated in owning assemblies; only tests consume it. Existing per-factory code/category/message tests remain the wire contract; a generated catalog does not represent messages or arbitrary inline errors.

## Tasks

| Task | Spec | Status |
| --- | --- | --- |
| Inspect exact source declarations and already installed generator API | S1 | Done |
| Add one-line marker opt-ins, static metadata and shared-code assertions | S2/S3 | Prepared |
| Run normal exact pull request CI | S4 | Pending |

## V1 architecture guard correction

- Exact V1 `813a8437cc5e38613abb0ec04511b7da208294ec` built successfully with all catalog metadata and failed the existing architecture guard `HostAndApiConsumeOnlyExposedModuleTypes` (Build 52773312938 and Integration 52773312933, ordinary 2160 passed / 1 failed / 56 intentionally gated skips). It reported Host's own JobsErrors marker as a module dependency. The generator emits the identical internal sealed `ResulTus.SourceGenerators.GenerateErrorCatalogAttribute` separately in every compilation; the existing NetArchTest name-only comparison cannot distinguish same-named local and external types.
- Retain the original forbidden full-name checks for all other types, including existing eight real dependency fixtures. Only remove the ambiguous exact marker name when the consuming assembly owns its own exact nonpublic sealed Attribute definition; a separate fail-closed Mono.Cecil metadata check detects any external same-name TypeRef scope. Added positive actual Host marker ownership and synthetic serialized Cecil local/foreign same-name regression. No gate/diagnostic suppression, new dependency or application changes. Exact V2 normal CI pending.

## V2 analyzer correction

- Exact V2 Build 52774780005 stopped at xUnit2031 in the new actual Host ownership test before tests ran. Use the supported Assert.Single(collection, predicate) overload in that one assertion, with the same predicate and expected cardinality. No analyzer suppression or other change. Exact V3 normal CI pending.

## V3 coverage and lookup contract

- Exact V3 Windows Build 52775425296: zero warnings/errors; 2,164 passed, 0 failed, 56 intentionally gated skips. Linux Integration 52775425168 ordinary tests match, plus 15 live SQL/Redis and 35 Auth coverage tests all pass. The original boundary tests and both new same-name identity branches pass. However, the existing module coverage gate correctly failed `BuildingBlocks.Abstractions` at 265/300 (94% floor), because generated catalog TryGet methods were not exercised.
- V4 adds a strongly typed lookup assertion for every entry in every existing catalog, exact code/category and null/empty/unknown/case mismatch failure with default metadata, matching the published generator's ordinal contract. No production/gate/threshold changes. Exact V4 normal CI pending.
