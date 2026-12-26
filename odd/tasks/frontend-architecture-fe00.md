# FE-00A/B/C/E — frontend architecture baseline and contract (#241)

Refs #231. Prerequisite for FE-00D and FE-NAV #240; this PR closes only #241.

Objective: integrate the complete approved frontend architecture guide as the repository's contract without prematurely rearranging or implementing code. Base: `f4a6a99065474bd47e3b6c7a0e8fb97044fd6c4f` (tree `5a179b40d4dfa41d69a919f3f736cc7f6dbd0347`). Documentation only.

## Specs

### S1 — Owner-approved guide and enterprise navigation

User request (verbatim, 27/12/2026): «Vale incorpóralo en FE-00. Además también queremos menús, para que el laboratorio no esté todo en la página de pronósticos. Vamos que vamos a empezar a ERPizar el proyecto».

Keep the full reviewed `FRONTEND_ARCHITECTURE.md` proposal, update its evidence and status, and add FE-NAV as the first visual delivery after FE-00. Current shell has local section state and a protected wildcard route; target is one modular, permission-aware route/menu model with existing business areas, no fake ERP sections. Mount only the active authorized destination, with a negative check for authorized but inactive destinations (no hidden DOM/queries/effects), preserve explicit grid/editor state and dirty navigation, in-memory auth, verified organization scope, permission filtering, accessible mobile/desktop shell, deep links, favorites/search, localization, and security exits. No new runtime behavior in this PR.

### S2 — Revalidated baseline

- Compared the actual source snapshot against the complete recursive Git tree of **the exact base**: all 257 tracked blobs from `Arquitectura.Client/` plus `ARCHITECTURE.md`, `AGENTS.md`, `MODULE_BOUNDARIES.md` matched (git blob SHA1 over header and bytes); tree not truncated.
- Counted physical lines with newline-aware `splitlines()`, production `.ts/.tsx` under `src` excluding `src/test` and `*.test.ts[x]`. 181 files / 17,417 lines; 82 component TSX, median 73 (54 ≤100 / 7 >200); DataGrid 89 / 8,302; 13 UI / 8 common.
- Textual scan of quoted static/reexport and literal dynamic imports, normalizing alias `@/`, relative paths and TS/index extension candidates: 726 unique resolved local TS/TSX links; CSS import intentionally outside the graph. Two type-direction cycle candidates verified in source: catalog `uiText`/ `uiText.en`, requests `linePricing` / `labRequestsApi`. This is a conservative diagnostic inventory, not an AST check and not evidence that every import is cycle-free.
- Read existing router, shell, organization workspace/scope, auth, dirty guard, config, npm scripts and representative modules. Clarify that the current root organization and weather sections are already locally distinct; new routes are not implemented. Both configured SPA servers fall back to index.html (nginx/Caddy); reload must not bypass in-memory authentication.

### S3 — Documentation entry points

Add `FRONTEND_ARCHITECTURE.md` at root. Cross-link from existing `ARCHITECTURE.md` and `AGENTS.md`, remove stale ResulTus version from the backend guide in favor of its authoritative central props. No duplicate project instructions, no back-end rule changes, no new ADR for the guide itself. Preserve existing explicit security and dependency rules.

### S4 — Subsequent FE-00D and validation

FE-00D remains a separate prerequisite before FE-NAV: use installed TypeScript compiler API plus Vitest to resolve alias and relative imports, type and runtime edges, reexports, and literal dynamic imports, record exact legacy edge exceptions and reject new violating edges/cycles; prove with positive/negative fixtures. Use existing test/lint CI, no new packages/workflows or mass migration. Document non-resolvable dynamics and remove exceptions as slices move. No implementation here.

Acceptance: documentation/link integrity, exact PR file scope, all applicable CI checks and GitGuardian green on exact head/synthetic merge tree. This read-only agent verified source claims, inventory and links against base and Library draft; does not claim locally executed builds or tests. CI evidence recorded on the PR before merge. No production deployment or branch deletion.
