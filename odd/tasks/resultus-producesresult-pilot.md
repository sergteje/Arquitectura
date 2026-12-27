# Result endpoint metadata adoption pilot

Objective: reduce repeated response metadata using ResulTus.AspNetCore 1.13.0 without changing the existing LabRequests API. Branch: feat/resultus-producesresult-238. Delivery: one pilot PR; no production deployment. Runner: xUnit real API Explorer/OpenAPI and repository CI.

## Specs

- S1 — "Eso es actualiza los paquetes en arquitectura y a ver si hay algo que podamos usar de los paquetes en arquitectura"
- S2 — "Me muestras el contenido del md modificado? Por cierto la adopción de las nuevas apis de ResulTus como van?"

## Tasks

| Task | Spec | Route | Status | Commit |
|---|---|---|---|---|
| T1: Inspect released metadata API and existing LabRequests declarations | S1/S2 | inline | Done | f4a6a990 |
| T2: Replace 16 equivalent explicit JSON success/ProblemDetails chains, preserve trace success-only | S1 | inline | Prepared | PR |
| T3: Compare all 17 mapped routes with native previous declarations in API Explorer and OpenAPI; verify native override controls | S1 | tests | Prepared; CI pending | PR |
| T4: Verify exact candidate CI, preserve branches and database/runtime behavior | S2 | CI | Pending | — |

## Log

- L1: "Eso es actualiza los paquetes en arquitectura y a ver si hay algo que podamos usar de los paquetes en arquitectura"
- L2: "Me muestras el contenido del md modificado? Por cierto la adopción de las nuevas apis de ResulTus como van?"
- L3: Main f4a6a990 already consumes ResulTus.AspNetCore 1.13.0. Its `ProducesResult<T>` adds only explicit metadata in a final convention; native/inferred metadata retains priority. The pilot has 16 multi-status chains and 57 repeated `ProducesProblem` calls; only those are replaced, retaining original DTOs, success statuses and errors, and leaving trace success-only. A static import scoped to the new helper avoids bringing competing HTTP conversion methods into scope. No route/auth/rate-limit, handler, application Result, database, packages or dependency changes.
- L4: The test maps actual LabRequests routes (including import/attachment routes) and native reference declarations on one disposable TestServer, compares the response status/CLR type/media sequence through API Explorer and exact OpenAPI responses including schema. Native control routes exercise validation-specific 400, native bodyless 429 and PDF/CSV/XLSX download metadata priority; actual Auth/Documents/DataTable endpoints remain untouched. Tests and all CI gates pending exact candidate.

- L5: Initial Build 52026775329 rejected the isolated OpenAPI test's generated XML-comment interceptor namespace (CS9137). Added only the compiler-requested `Microsoft.AspNetCore.OpenApi.Generated` interceptor namespace in the test project; no diagnostic suppression, dependency or lock change. Exact candidate b7c72a6 Build 52027079248 passed 1,375 ordinary tests, zero failures, including the new real OpenAPI/ApiExplorer regression. NuGet lock reproducibility 52027079325 passed.
- L6: Non-force synchronization with merged master `54d75d0b50a3166780440bdf64ef9ae8080e9227`: #237 changes 27 disjoint files, no overlap with pilot's four files. New tree retains all current master content and the three exact pilot implementation/test blobs plus this evidence log. Full CI of synchronized candidate required before merge.
