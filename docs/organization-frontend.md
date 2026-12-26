# LAB-03 — explicit organization selection and scoped UI

The laboratory starts with **no selected organization**. The authenticated user chooses
one of their server-listed active memberships; the client then fetches the exact explicit
context and effective permissions. IDs are canonical positive BIGINT decimal strings
throughout (never JavaScript numbers). Empty membership lists are legitimate. An unavailable
context, invalid response, revoked membership or permission failure does not infer fallback
membership or grant access.

The selection is in memory only, independent across browser tabs and authentication epochs.
Changing selection aborts its old scope synchronously. A verified scope is a **UI lease**,
not a server authorization grant. Both membership/context queries revalidate on focus,
reconnect, explicit refresh and every 30 seconds in the foreground; revocation observed
in a response invalidates the lease and requires explicit reselection. Every protected
future API must independently check actor, organization and exact permission server-side.
There is no instant push revocation mechanism. Expected HTTP denials, absent or invalid
context and identifier validation are discriminated Result failures (status and stable
ProblemDetails code), not deliberately thrown exceptions. Only unexpected runtime/transport
failures and cancellation use the rejected-promise query path.

## Future scoped controls

Mount organization-specific UI as children of OrganizationWorkspace (or reuse
OrganizationScopeBoundary with a freshly server-verified context). The subtree gets its
own query client, deleted on scope/permission revision change or logout. Use
`useOrganizationQuery` with the explicit organization/session/user/revision key prefix,
and `runInOrganization` for operations that consume an AbortSignal and assert the
current lease before and after awaiting. An authorization failure invalidates the
lease and refreshes membership; use `scope.invalidateAccess()` when a provider reports
membership revocation. Scoped views should be queried using the verified scope, never
a global table/provider. No protected business endpoints are implemented here.

For future grid preferences, `await createOrganizationGridPersistence(scope, tableKey,
remoteProvider?)` creates storage/cache keys under the user + canonical organization +
local session epoch + deterministic SHA-256 fingerprint of sorted unique effective grants +
encoded table namespace and a matching message channel. The manager also validates
organization, user, session epoch and grant fingerprint on incoming messages, even if a
channel is shared by mistake. The digest is presentation/cache identity, not a secret or
a grant; raw permission codes are not stored in the key. A permission change invalidates
the active lease; restoring identical grants may recover its own former layout. A local
epoch is not a globally unique authentication session identifier and is never authorization.
It rejects inactive leases; remote providers receive the verified scope and abort signal
and must authorize every request independently. With no scoped remote provider, it
does **not** fall back to global preferences/views. Persist only non-sensitive layout
preferences; no record data, auth tokens, memberships or permission grants are persisted.
A verified same-user/same-company/session partition with identical grants may recover its own layout choices.
The future server must independently validate any restored filter/column before use.
The existing global DataTable adapter fails closed inside an organization boundary
because there are no scoped DataTable endpoints yet. Existing global preferences,
views and keys remain unchanged. Weather is explicitly labelled as global and is
outside the scoped query client.

## Development and CI

The Integration browser test registers generated fictitious accounts and provisions
three isolated organizations in the disposable SQL service, retaining an independent
administrator in each. It verifies BIGINT IDs above JavaScript's safe integer boundary,
distinct permissions, inaccessible membership, independent tabs, no implicit admission
and same-session server-side revocation. The fixture runs only in Integration CI with
its explicit SQL container and local API, removes its organization rows and does not
expose an application endpoint or use real email addresses. Traces/screenshots/video
are disabled for that test to avoid recording generated credentials. No production
database or tenant is used.

Run frontend lint, unit tests and build as usual. Local Playwright runs skip the
organization fixture unless the disposable Integration environment is configured.
