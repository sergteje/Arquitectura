# LAB-15 — Reusable frontend controls

Objective: establish safe, accessible form and remote lookup building blocks without ERP modules.
Issue: #163
Design: docs/frontend-controls.md
Delivery: linked pull request, development and CI only; preserve branches.

| Task | Acceptance |
|---|---|
| Form guard | Dirty editor confirms explicit close and SPA navigation; successful save bypasses confirmation; forced security exit is never blocked. |
| Existing form validation | Existing Zod/RHF errors and localized accessible form status; no dependency changes. |
| Remote lookup | Bounded paginated search, cancellation, stale-response rejection, stable record identity, keyboard and loading/error/empty states. |
| Session/context | Source, authorized scope and session epoch isolate cache and late requests; server remains authoritative. |
| Weather demonstration | Reuse the real DataTable provider and existing editor; no production or ERP data. |
| Verification | Frontend lint/build/unit and real browser integration; no merge before exact CI. |
