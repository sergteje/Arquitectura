# LAB3 FE-03 — Accessible reusable form controls

Issue: #263, roadmap #231. Baseline `2bd89514`. Design: [FRONTEND_ARCHITECTURE.md](../../FRONTEND_ARCHITECTURE.md).

- `components/ui/fields.tsx` contains a composition of the existing Input and Label and the native select. `TextField` handles a native input (including date/password, exact decimal strings via `inputMode="decimal"`); `SelectField` accepts native options and string values, with no business rule or coercion. Generated or explicit ids connect labels, present hints and present errors; disabled, required, and readOnly remain native semantics.
- Migrate the existing password/reset fields, requests subject and typed dynamic values, document series and organization settings. Keep the validation, scope, request/receipt and dirty-guard logic inside each owner. No dynamic form framework or new package.
- PendingButton communicates pending state to assistive technology and disables the native button, never replaces the existing in-flight check. Existing FormStatusMessage, recovery and guard logic remain in place.
- Weather uses the existing RHF/Zod resolver without an unsafe cast: the form already supplies an empty string for summary via defaultValues, so the schema uses the same concrete string type. No changes to the rowversion/409/404 handling.
- Date and decimal do not get pass-through wrapper components solely to rename props. Complex editors keep their local domain state.

Acceptance: Vitest checks associations, uniqueness, FormData values beyond safe integer, exact decimal, date, required/read-only/disabled, pending and localized direct editor error state; real browser request editor exercises the description during invalid and corrected entry. Existing account change/reset, weather create/update and conflict, settings and series browser scenarios remain. The frontend architecture test, lint, build and exact CI must stay green; no branch deletion or production actions.
