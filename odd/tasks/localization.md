# LAB-17 — internationalized frontend

Issue: #165. Depends on LAB-03 #151.
Design: docs/localization.md

| Task | Acceptance |
|---|---|
| Locale | Select es-ES/en-US, persist language-only preference, update HTML lang and UI without remounting form or organization context. |
| Catalog | Typed parity and placeholders, translated UI labels and validation, Intl formatting. |
| API | Stable error codes/status localized, expected business failures remain Results, technical details unchanged. |
| Metadata | Translate known presentation identifiers/options; preserve user labels, row values, protocol IDs and views. |
| Cache | Locale-sensitive presentation keys and organization/session partition; culture-invariant raw data/preferences. |
| Tests | Alternate languages in tooling and real browser, verify preservation of dirty form and user data, exact CI before merge. |
