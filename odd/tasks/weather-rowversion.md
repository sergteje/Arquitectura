# LAB-CONC — Weather rowversion pilot (#249)

## Scope and evidence
Sergio 27/12/2026 01:35 CET: «También habrá que hacer prueba por ejemplo en pronósticos con lo de rowversion».
Baseline b55ed2b: Weather is globally authenticated, not an organization-scoped dataset. Read + mutation
contracts, Dapper procedures, cache keys, Weather grid rows/editor/delete and disposable tests only.
No new dependencies, no production deployment or changes to shell/route composition.

## Contract
CREATE/GET/list/UPDATE return opaque uppercase 16-character hexadecimal `version` (eight bytes).
PUT requires `expectedVersion` in JSON; DELETE requires `?expectedVersion=<hex>`. Malformed or missing
value is 400; absent row 404; stale version 409 with WEATHERFORECAST_CONFLICT. No stale auto-retry.
SQL compares the caller's version with the row under UPDLOCK/HOLDLOCK in a short transaction,
including a key-range lock for an absent ID. Writes retain the `WHERE Id AND Version=@ExpectedVersion`
CAS predicate. INSERT and UPDATE obtain their versions from OUTPUT of the actual write; a timestamp
or a second read is not a version. UpdatedAt remains separate. SQL Server deploy adds rowversion
via the existing DACPAC model and preserves the Weather identity PK.

Grid leaf rows carry `__version` as eight raw SQL bytes internally, converted to canonical hex by the Weather grid provider (same `Convert.ToHexString` as DTOs); malformed values are omitted. This field is not a grid
column: it is excluded from definitions, allowed sort/filter/group fields and exports. A group row
does not carry a rowversion. The mutation snapshot is captured when the user opens a row/editor,
not obtained at submission. The conflict editor retains the user's draft and disables stale submit;
explicit discard/reload fetches the latest values/version via GET `?fresh=true` bypassing Redis cache, cancel follows the existing dirty guard.
A stale delete reports the conflict, closes the confirmation and refreshes the grid; no delete retry.
After REC-04 (#360), omitted detail `fresh` also reads SQL; `fresh=false` is explicit stale-tolerant cache opt-in. The page remains tolerant. Existing conflict reload stays fresh. Cache key format changes without changing the generation/invalidation prefix, so legacy entries
without a version cannot be reused.

## Validation
- Contract validation: exactly 16 hex, including lowercase; direct invalid handler calls fail as Result.
- Repository failure classification and handler conflict/not-found preserve original errors.
- Live Integration: two independent authenticated clients contend with the same read version,
  exactly one commits, the other 409; later stale PUT/DELETE 409; malformed 400; no stale overwrite,
  successful renewed PUT, GET/list/Grid version equality and final delete/missing 404.
- E2E: two browser contexts independently edit; preserve losing draft, explicit refresh, submit
  fresh version; stale delete refresh and fresh successful delete. Existing CRUD/selection/export
  regressions retained, CSV/XLSX tests include non-exported `__version` metadata.
- CI exact head required before merge. No lowered gates, no force push, no branch deletion.

Initial CI Build exposed CS1501 (`Result.Success(value)` is not the generic factory). Corrected to
`Result<T>.Success/Failure` on new generic paths. Frontend was green on initial head. Independent review
caught E2E pagination risk: both browsers now search the unique summary before interacting with the row.

Review additionally identified stale visible rows after a 404 mutation. Both 404 and 409 invalidate
the existing grid query, without retrying the mutation. Unit UI regression checks each status.
Missing edit (404) displays a distinct inline message, keeps the draft intact and blocks further writes.
The two-browser scenario also removes a record while the other editor stays open, then asserts 404 and draft retention.

Second exact CI built backend/front, passed ordinary tests, Deployment, Grid benchmark and dependency
security. Live SQL proved CAS/conflict/validation but exposed SQL Server rowversion conversion returning
padded binary characters instead of canonical hex. The provider now converts eight raw bytes via .NET;
regression exercises flat, grouped (no version), and drilled-down leaf metadata against the persisted version.

Third exact CI: backend/frontend, Deployment, Grid benchmark, Auth lifecycle and Dependency security
passed. Live SQL proved CAS, flat/group/leaf version equality, and full CRUD; live SQL 12/12 and auth
33/33. Combined Weather coverage reached 89/90: downloaded exact diagnostic artifact 17946630735
and located the sole uncovered line in the generated WEATHERFORECAST_WRITE_ERROR factory. Added
Dapper protocol tests with malformed write receipts (unexpected status, absent/short version, invalid
identity), asserting a typed Unexpected result rather than allowing a malformed success. No floor change.

Fourth exact candidate 1132c718: all six workflows and 17 official checks, including GitGuardian,
passed. Integration run 52035845927: 1,405 ordinary tests, 51 intentional skips, live SQL/Redis 12/12,
auth live 33/33, Playwright 45/45, Weather 90/90, API 62/62, combined 11,187/12,264 lines (91.22%).

Sync with master 5c875f96 after #254 frontend guard and #247 generated Mediator markers; master
push 52037442817 Integration attempt 2 and all six workflows passed. Original feature's 39 paths
and ten upstream changes are disjoint. The new generated behavior regression now passes the exact
16-hex version to the command and verifies eight expected bytes on the repository calls. The original
caller cancellation tokens and post-commit CancellationToken.None invalidation assertions are unchanged.
No merge to master until exact synchronized CI and the frontend guard pass.
