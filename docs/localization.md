# LAB-17 — language and presentation contract

Spanish (es-ES) is the default, English (en-US) is selectable on sign-in and the
authenticated application. Only the language preference is stored in
`arquitectura-language`; it is not an organization, credential or permission preference.
The selector updates HTML lang and current UI in place, including between tabs, without
recreating the router, active editor, organization lease or DataGrid configuration.

## Typed catalog

`uiText.ts` defines the canonical Spanish keys, and the English catalog must satisfy
the same keys at build time. Tests compare both catalogs' placeholders, plural forms and
known operator labels. Components subscribe to the language state and interpolate only
presentation labels; Intl formats numbers, dates and booleans. Recognized validation
messages are stable catalog keys so an already-invalid form changes language without
resetting its values or dirty state. User-entered content is never translated.

Backend ProblemDetails codes are stable protocol identifiers. The frontend maps known
codes and statuses in both cultures; unknown codes have the localized fallback and
the original code remains available. Original technical details are preserved separately
where displayed; they are not machine-translated or inferred by matching prose.
Expected business errors in new organization flows remain discriminated Results.

## Metadata and cache identity

DataTable API metadata is currently culture-invariant database configuration. The UI
localizes the repository-owned Weather schema by table/column identity and known seeded
label, and the declared option label by exact option value and known original label.
The underlying column identifiers, option values, filtering/sorting requests, arbitrary
custom labels, row values and saved view names stay untouched. Unknown metadata keeps
its backend-provided display label. No database or business-value migration is performed.
Server-generated CSV/XLSX exports keep their canonical server-side headers; this change
does not silently alter a file format or impose presentation culture on its data.

Definition and organization presentation query keys include the language; organization
queries remain independently partitioned by verified organization/session/user/permission
lease. Remote record lookup presentation is likewise keyed by language. Raw server data,
saved preferences, views and persistent raw definitions are culture-invariant; only their
presentation is derived with the locale. The global DataGrid remains explicitly global.

## Verification

Run the existing frontend lint/build/unit suite and real Integration Playwright.
The browser test changes language before sign-in, verifies server-backed Weather metadata
and changes language in another tab while an unsaved form is open. It preserves the
original draft, displays the translated discard prompt, and verifies persisted language
after reload. Unit tests cover key/placeholder parity, known errors and operators,
Intl formatting and stable query/user values.
