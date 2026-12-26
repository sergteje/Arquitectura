# Reusable frontend controls (LAB-15)

The existing React Router, React Hook Form, Zod, TanStack Query and shadcn/Radix controls
implement the laboratory UI; there are no new packages or server contracts.

## Editing records

Use `useFormLeaveGuard({ dirty, saving }, isActive)` once per active editor in a React
Router **data router** (the app uses `createBrowserRouter`). The editor owns its values
and validation (React Hook Form + Zod and the existing FormMessage components).
Pass its dirty/pending flags to `FormStatusMessage` and the guard, and render
`FormLeaveConfirmation` with that guard. Intercept explicit close, Cancel, modal close,
Escape and deliberate logout using `guard.requestLeave(close)`. A rejected validation or
failed request keeps the editor open. When saving succeeds close/reset directly, rather
than calling requestLeave. During a save the guard prevents SPA navigation and explicit
dismissal; the browser's built-in beforeunload warning is best-effort, as browsers can
suppress it. Forced session revocation must always bypass confirmation.

Weather's real create/edit form illustrates the pattern. All user-visible messages use
the existing es-ES typed catalogue (the native browser unload warning is browser-localized).

## Selecting a remote record

`RemoteRecordLookup<T>` accepts `loadPage({ search, page, signal })`, returning
`{ items, hasNextPage }`, and functions to extract stable unique string IDs and human-readable
labels. It debounces text, immediately invalidates selectable results when search changes,
resets to page one, aborts obsolete requests, displays accessible pending/error/empty states
and pages explicitly. Type, use ArrowDown to focus the first result, then ArrowUp/Down
between results; Enter selects the focused result. Tab works normally.

The authenticated session epoch, required sourceKey (including provider/filter identity)
and scopeKey (authorized server-context identity) partition the query cache and remount the
lookup when they change. Do not put credentials in keys. Always pass the AbortSignal to the
network request. The server must independently enforce the selected scope and authorization
on every lookup and command; cache partitioning is not an authorization boundary.
The Weather demo uses the established global WeatherForecasts data table, ten rows per
page, stable Id sort, the session-aware REST adapter and opens the existing editor upon selection.
No tenant or private data providers were added.

## Validation

Run npm lint, test:run and build in Arquitectura.Client. Isolated tests cover explicit
cancel/discard, SPA navigation, unload, saving/forced exit, obsolete responses, auth/context
changes, pagination/keyboard and invalid/empty results. The Weather Playwright tests run
against the disposable real API and SQL database in the existing Integration workflow.
