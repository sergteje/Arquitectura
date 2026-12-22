# Shared views

Objective: shared DataGrid views are visible to all authenticated users of the same table; non-owners get read-only access while the owner edits, deletes, sets default and toggles sharing.
Branch: feat/shared-views
Delivery strategy: ask-on-risk
Test runner: `dotnet test Arquitectura.Tests/Arquitectura.Tests.csproj -c Release`; frontend `npm run test:run` in `Arquitectura.Client`

## Specs

### S1 - Visibility and ownership contract

Shared views are visible to every authenticated user for the same table. Non-owners have
read-only access (list, read, apply); the owner can edit, delete, set default and toggle sharing.
User decision (verbatim): "Solo lectura para quien no es dueño, el dueño las puede editar/borrar etc"
Assumption: this selects the proposed option of visibility to all authenticated users (no roles or allowlist).

### S2 - API and DTO

- `DataTableViewDto` adds `isOwner` so clients know whether the caller owns the view.
- `GET /views` returns the caller's own views plus shared views of the same table; `isOwner` and
  `isDefault` are viewer-scoped (non-owned shared views report `isDefault=false`).
- `GET /views/{id}` returns an owned or shared view of the routed table.
- `PUT /views/{id}`, `DELETE /views/{id}` and `PUT /views/{id}/default` require ownership and keep
  answering 404 `VIEW_NOT_FOUND` for non-owners (no existence leak).
- `POST /views` and `PUT /views/{id}` accept `isShared` and persist it; the owner can create a
  shared view and toggle sharing.
- `VIEW_SHARING_NOT_SUPPORTED` is retired.

### S3 - SQL stored procedures

- `sp_CreateUserTableView` accepts `@IsShared` and stores it.
- `sp_UpdateUserTableView` accepts `@IsShared` and updates it for owned views only.
- `sp_GetUserTableViews` returns rows where the caller is the owner or `IsShared = 1`, with computed
  `IsOwner` and viewer-scoped `IsDefault`; own views are listed first.
- `sp_GetUserTableViewById` returns an owned or shared row with computed `IsOwner` and
  viewer-scoped `IsDefault`.
- `sp_DeleteUserTableView` and `sp_SetDefaultUserTableView` stay owner-scoped.

### S4 - Frontend views menu

- `GridView` includes `isOwner`.
- The create form has a working "Share view" checkbox; owner updates preserve and can toggle `isShared`.
- Non-owner entries are read-only: they can be applied but expose no rename, delete, default or
  share controls.

### S5 - Docs and tests

- Backend tests cover shared create/update, non-owner read, non-owner mutation rejection, DTO shape
  and SQL procedure support.
- Frontend tests cover shared read-only rendering and owner share toggling.
- `docs/datagrid.md`, `ENDPOINT_INVENTORY.md` and `ROADMAP.md` are updated.

## Tasks

| ID | Spec | Route | Status | Commit |
| --- | --- | --- | --- | --- |
| T1 | S1-S3, S5 (backend SQL, contracts, handlers, tests) | inline | done | `99ac056` |
| T2 | S4-S5 (frontend menu, types, tests) | inline | done | frontend/docs commit on `feat/shared-views` |
| T3 | S5 (docs and roadmap) | inline | done | frontend/docs commit on `feat/shared-views` |

## Log

### L1 - user decision (2026-12-22)

> Solo lectura para quien no es dueño, el dueño las puede editar/borrar etc

Context: answer to the product question about whether shared views are visible to all authenticated
users or limited to roles/allowlist; it selects all authenticated users with owner-only management.

### L2 - implementation and verification (2026-12-22)

- T1 committed in `99ac056`: SQL view procedures, DTO `isOwner`, shared-aware list/read, owner-only
  mutations (`VIEW_NOT_FOUND` for non-owners), `isShared` persistence, retirement of
  `VIEW_SHARING_NOT_SUPPORTED`, backend tests and SQL model checks.
- T2/T3: frontend `GridView.isOwner`, working share checkbox on create, owner share toggle, read-only
  shared rows without mutation controls; docs, endpoint inventory, roadmap and datagrid log updated.
- Checks: `dotnet build Arquitectura.Cli.slnf -c Release` 0 warnings/0 errors; backend 470/470;
  frontend 78/78, `npm run lint` clean, `npm run build` OK; live SQL Server 2022 probe on a scratch
  database executing the updated procedures passed (`SQL_PROBE_OK`) and scratch DB/container cleaned up.
- Risk: item 2 (shared view visibility and owner-only mutation guards).

### L3 - independent verification and probes (2026-12-22)

- Independent `gentle-ai-verify` verdict: S1-S5 met, no blockers. Advisories addressed with
  regression probes: SQL model assertions for `sp_GetUserTableViewById`'s viewer-scoped `IsDefault`
  case and `sp_SetDefaultUserTableView` owner scope; frontend rename test asserts an owned shared
  view keeps `isShared=true`.
- Re-ran backend (470/470) and frontend (78/78, lint clean, build OK) after the probes.
