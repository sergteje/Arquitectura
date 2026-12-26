# LAB-03 — organization context and frontend scope

Issue: #151. Depends on LAB-01 #149 and LAB-02 #150.
Design: docs/organization-frontend.md

| Task | Acceptance |
|---|---|
| Selector | No implicit organization; list active memberships, handle empty/errors, verify explicit BIGINT string context and grants. |
| Scope | Separate session/company query client and keys, abort switch/obsolete work, reject late results and invalid responses, revalidate membership and permissions. |
| Preferences/views | Separate local storage and broadcast by user/company, guard remote provider and require explicit scope; no global artifact leakage or fake scoped APIs. |
| Weather | Remains global; existing grid, preferences and views continue unchanged. |
| Verification | Isolated scope, auth, race and persistence tests; real SQL/API/browser fixture with distinct grants; exact CI. |
