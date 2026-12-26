# LAB-18 — Neutral approval workflow (#166)

Depends on #154, #156, #157, #161, #164. Development/CI only, no ERP business effects.

- Consume actual ResulTus.Workflow 0.3.1 with existing ResulTus core 1.8.0; immutable typed
  workflow composes validation, authorized read-only context, conditional separation and a
  single terminal SQL UoW. No fabricated compensation or swallowed domain errors.
- Explicit draft→submitted→approved/rejected→executed graph, terminal rejection/execution.
  Separate execute permission and current actor/org grants. Creator and submitter may not
  approve/reject their own request.
- SQL authoritative authorization, separation, receipt replay, state/rowversion CAS, safe
  functional audit and durable outbox in one transaction. Explicit retries use original key.
- Preserve custom field schema completeness on first submit; transitions don't mutate custom values.
- Current read/own-scoped bounded safe history API; browser flags are convenience only.
  Integrate actual notification/PDF/master-detail workflow after dependencies.
- Verify ordinary and live SQL/API, current revocation, unauthorized own/foreign counts, exact
  replay even after advanced state, two organizations, approve-vs-reject CAS race, failed
  outbox insert rollback and bounded history. Keep existing floors, actual lock and CI.

ResulTus feedback: actual Workflow Result error and cancellation propagation consumed in this
laboratory. Earlier LAB-09 exposed analyzer interoperability false positives in the official
Testing assertion helpers, tracked separately in ResulTus #224 with minimal reproducible controls.
No assumed new library defect.
