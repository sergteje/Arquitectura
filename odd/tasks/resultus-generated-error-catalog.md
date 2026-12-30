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
