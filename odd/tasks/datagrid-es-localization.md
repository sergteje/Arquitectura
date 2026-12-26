# DataGrid — coherent Spanish UI (#146)

## Scope

- Use the typed `Arquitectura.Client/src/lib/uiText.ts` Spanish catalogue for user-facing controls, hints, accessibility names and messages in the reusable grid and weather example/auth shell. `t` interpolates named arguments and handles singular counts; `uiLocale` is explicitly `es-ES`. Native `Intl` formats date, number and currency values, retaining an explicitly supplied currency/locale.
- The technical operator, column, view, export and status identifiers remain unchanged. `operatorLabel` maps operator IDs to labels, never the reverse; user-entered text, saved views, CSV/XLSX data and API/SQL query semantics are not translated.
- Map known RFC 9457 error codes and statuses to Spanish messages. Do not compare English error strings to choose translations. Original API problem details and codes remain available; the export status's unstructured original text is available as technical detail. Unknown codes retain a Spanish fallback and the code for diagnosis.
- Translate the shipped WeatherForecasts option **labels**, not their values, through the seed and an idempotent metadata migration that preserves custom labels, object attributes and order, and increments definition version only when a change is made. Apply the migration in existing development databases before using the Spanish example.
- No additional package, deploy, or full multilingual language switch. A future locale can extend the catalogue and provide localized server-defined metadata; do not pretend arbitrary user content or arbitrary provider messages are translated.

## Acceptance

- TypeScript build and lint, all Vitest tests (including operator labels, Spanish count/number/date formatting, original problem detail preservation) and real Playwright workflows continue to pass.
- Playwright asserts `lang=es-ES` and Spanish accessible labels/controls, including `Warm` option text `Templado` while the selected value remains `Warm` and filter requests preserve operator IDs.
- SQL live tests assert seeded localized labels and upgrade idempotence preserving values and custom metadata.
