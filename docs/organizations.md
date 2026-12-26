# Organizations: LAB-01

Organizations and memberships are an additive laboratory security foundation, not ERP domain data.
An authenticated caller can list their own active organizational memberships through
`GET /api/organizations` and explicitly resolve an organization through
`GET /api/organizations/{organizationId}/context`. IDs are positive BIGINT values, serialized as
decimal strings to prevent JavaScript precision loss. No organization is implicitly selected or
assigned on registration; a user without membership receives an empty list. LAB-02 extends the explicit membership model with controlled role and membership administration below; no self-admission is exposed.

Both procedures check the current SQL user, membership and organization are active. A valid bearer
token alone, a guessed organization ID, or arbitrary request headers cannot establish membership.
An unknown, inactive or non-member organization returns the same 404. Missing or nonpositive
scope cannot be resolved; the contract rejects null and nonpositive values (400), while a path
with no identifier does not map to the context endpoint. Database faults are failures, never grants.

Other modules may use the request-scoped `IOrganizationAccess.ResolveAsync` contract and must
provide the explicit organization ID; it checks membership each time. This is not an authoritative
cached grant or a transaction-wide guarantee. Future protected business changes must enforce their
organization predicate and authorization atomically with the database write. Existing global
Weather data is unchanged; this does not retrofit tenant isolation into existing endpoints.

The schema contains no seeded organizations or memberships. Integration tests create two
disposable fictitious organizations and users against the development/CI SQL database, then
remove the organization fixtures. No production rollout or tenant migration is implied.

## LAB-02 — roles and effective permissions

Roles belong to an organization. Membership/role and role/permission foreign keys include
the organization identifier, so SQL rejects a cross-organization assignment. The finite
permission catalog is enforced in SQL and `OrganizationPermissionCodes`:
`organizations.roles.manage`, `organizations.members.manage`, `requests.read`,
`requests.read.own`, `requests.notes.read`, `requests.customFields.manage`,
`requests.write`, `requests.approve`, `requests.execute`, `documents.read`, `documents.write`,
`documents.delete`, `jobs.read`, `jobs.manage`, and `notifications.read.own`. Future actions must add an explicit known code where
needed; these names alone do not enable any future module or endpoint. Custom-field schema administration is explicitly separate from request row and Notes access; no grant is added automatically.

Every query checks active user + organization + membership against SQL, and effective
permissions are the union of assigned role grants. Organization responses are marked HTTP `Cache-Control: no-store`, including authorization denials; browser or proxy caching must not preserve a stale role/member snapshot. There is no wildcard, implicit administrator,
role from JWT claims, cache, or authorization from an organization header. An active membership
with no grants returns an empty permissions array. Other modules use
`IOrganizationPermissionAccess.RequireAsync(orgId, code, token)` for a fresh server-side
check, never for a reusable grant. For an atomic protected mutation, lock the relevant
organization row with `UPDLOCK,HOLDLOCK` in a serializable transaction, recheck active
actor/user/organization and the exact code via `dbo.fn_OrganizationPermissions`, scope all
target rows by organization, and commit authorization and the mutation together. Do not retry
a write blindly.

### HTTP API

All calls require bearer authentication. IDs for organizations and roles are positive BIGINT
decimal strings in JSON and path segments. User IDs remain INT. Body role IDs are canonical
decimal strings (no leading zero, sign, whitespace or numeric JSON value).

| Method and suffix (under `/api/organizations/{orgId}`) | Permission | Request / success |
|---|---|---|
| GET /permissions | Active membership | 200 `[{code}]`, current actor only |
| GET /roles | Manage roles **or** manage members | 200 `[{roleId,name,permissions:[{code}]}]` |
| GET /members | Manage members | 200 `[{userId,isActive,roles:[{roleId}]}]`, no global account directory |
| POST /roles | Manage roles | `{name,permissionCodes:[string]}` → 201 `{roleId}` |
| PUT /roles/{roleId} | Manage roles | Same shape; full replacement → 200 `{roleId}` |
| PUT /members/{userId} | Manage members | `{isActive,roleIds:[string]}`; full replacement → 204 |

An administrator may only modify an existing role or membership whose assigned permissions
are a subset of the actor's current effective grants, and may only assign codes/roles in that
subset. An organization member without role administration cannot edit definitions; one without
member administration cannot edit memberships. This prevents self-escalation and changing higher
privilege grants. Setting membership inactive requires an empty role list and revokes all of its
assigned roles. Reactivation explicitly reassigns roles. A normal registration confers nothing.
There is deliberately no account search, global user ID discovery or implicit admission; LAB-02a below adds explicit invitations without querying global accounts. The trusted laboratory fixture provisions the first administrator only. No real emails are sent.

Anonymous/invalid actor: 401. Missing/nonpositive scope: 400 (unmapped paths: 404).
Unavailable organization, non-member, or inactive boundary: 404 `ORGANIZATION_NOT_FOUND`.
Active member lacking permission: 403 `ORGANIZATION_FORBIDDEN`.
Unknown/out-of-scope role or member: 404 `ORGANIZATION_RBAC_TARGET_NOT_FOUND`.
Malformed grants/IDs/names: 400 `ORGANIZATION_RBAC_INVALID`.
Duplicate role name: 409 `ORGANIZATION_ROLE_NAME_CONFLICT`.
Loss of the last active user holding **both** administration permissions: 409
`ORGANIZATION_LAST_ADMIN`. No bypass is exposed. SQL writes serialize by organization
and check the actor and last-administrator invariant *inside* their transaction; simultaneous
self-demotions cannot both succeed. Failed attempts roll back completely. Every successful
RBAC mutation writes an atomic audit row with organization, actor, action, target, UTC time
(no credentials or tokens). No sensitive data is returned by the administrative endpoints.

Trusted development/CI SQL fixture provisioning creates the organization, active memberships,
a role containing both administration permissions, and assigns it to the initial active admin.
It must leave the invariant true before opening the organization for use. Such provisioning and
direct global account deactivation are outside the RBAC mutation API: trusted operators must
not disable the last administrator without first restoring another active administrator. The
laboratory recovery procedure is explicit SQL fixture administration, not a bypass, default
grant, public self-join, or production runbook. No data are seeded into an existing tenant.

### Reproduce the initial two-organization lab in Development

Only use an isolated development database created from the current DACPAC; never run this in a
real tenant. Start the existing development Host and register two fictitious users
(`POST /api/auth/register` using distinct `example.invalid` emails and fresh locally generated
strong passwords, not committed secrets). Read their INT IDs from each response's `user.id`.
Use a trusted developer's local SQL connection, substituting those two positive IDs:

```sql
DECLARE @UserA INT = NULL; -- replace NULL with the first registered fixture ID
DECLARE @UserB INT = NULL; -- replace NULL with the second registered fixture ID
IF @UserA IS NULL OR @UserB IS NULL OR @UserA=@UserB
BEGIN
    SELECT N'Use distinct existing fictitious user IDs' AS FixtureError;
    RETURN;
END;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF (SELECT COUNT(*) FROM dbo.Users WHERE Id IN (@UserA,@UserB) AND IsActive=1)<>2
BEGIN
    ROLLBACK TRANSACTION;
    SELECT N'Both fixture accounts must be active' AS FixtureError;
    RETURN;
END;

DECLARE @OrgA BIGINT, @OrgB BIGINT, @RoleA BIGINT, @RoleB BIGINT;
INSERT dbo.Organizations(Name,IsActive) VALUES(N'North lab',1);
SET @OrgA=CONVERT(BIGINT,SCOPE_IDENTITY());
INSERT dbo.Organizations(Name,IsActive) VALUES(N'South lab',1);
SET @OrgB=CONVERT(BIGINT,SCOPE_IDENTITY());
INSERT dbo.OrganizationMemberships VALUES(@OrgA,@UserA,1),(@OrgB,@UserB,1);
INSERT dbo.OrganizationRoles(OrganizationId,Name) VALUES(@OrgA,N'Lab admin');
SET @RoleA=CONVERT(BIGINT,SCOPE_IDENTITY());
INSERT dbo.OrganizationRoles(OrganizationId,Name) VALUES(@OrgB,N'Lab admin');
SET @RoleB=CONVERT(BIGINT,SCOPE_IDENTITY());
INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode)
VALUES(@OrgA,@RoleA,'organizations.members.manage'),(@OrgA,@RoleA,'organizations.roles.manage'),
      (@OrgB,@RoleB,'organizations.members.manage'),(@OrgB,@RoleB,'organizations.roles.manage');
INSERT dbo.OrganizationMembershipRoles VALUES(@OrgA,@UserA,@RoleA),(@OrgB,@UserB,@RoleB);
IF dbo.fn_OrganizationHasAdministrator(@OrgA)=0 OR dbo.fn_OrganizationHasAdministrator(@OrgB)=0
BEGIN
    ROLLBACK TRANSACTION;
    SELECT N'Fixture missing administrator' AS FixtureError;
    RETURN;
END;
COMMIT TRANSACTION;
SELECT CONVERT(VARCHAR(20),@OrgA) AS northId, CONVERT(VARCHAR(20),@OrgB) AS southId;
```

With each user's existing bearer token, call `GET /api/organizations` then
`GET /api/organizations/{orgId}/permissions`. Each sees only their own lab and management
permissions; crossing IDs returns 404. To test role administration without changing
permissions available to the actor, create a role containing only administration permission(s)
already held by that actor. To test member administration, trusted fixture SQL may provision
another existing fictitious user's explicit membership with no assigned role; then the admin
assigns an existing role using the HTTP API. For subsequent admission, prefer the explicit invitation flow below. Remove the disposable database/volumes at the end of the development experiment.

## LAB-02a — explicit invitations and admission

The trusted laboratory fixture still provisions initial administrators; normal account
registration gives no organization membership. An existing registered user voluntarily shares
their own INT user ID with an administrator (from their signed session/user profile).
No global account lookup/list/search API exists. Issuance deliberately does not confirm whether that
ID belongs to an active, inactive or nonexistent account. Internally, SQL records a private
boolean snapshot of exact-ID registration and active state while returning the same 201 receipt
regardless of that bit. The bit is never included in the administrative list or audit. A target
that did not yet exist or was inactive at issuance remains ineligible even if that ID later
becomes active. An invitation target is a positive ID without a global Users foreign key, and
the user must still exist, be active and be the same signed actor at acceptance.
An existing organization membership, including inactive, is managed via the existing member API,
never replaced by an invitation.

| Method and suffix (under `/api/organizations/{orgId}`) | Authorization | Request / success |
|---|---|---|
| GET /invitations | Manage members | 200 most recent 100 `[{invitationId,targetUserId,issuerUserId,expiresAtUtc,state,roles:[{roleId}]}]`; no token/hash or global identity details |
| POST /invitations | Manage members | `{targetUserId,roleIds:[string]}` → 201 `{invitationId,organizationId,token,expiresAtUtc}` |
| POST /invitations/accept | Signed active target, matching one-time invitation | `{token}` → 200 `{organizationId}`; does not require existing membership |
| DELETE /invitations/{invitationId} | Manage members, snapshot grant subset | 204; revokes pending invitation |

The 256-bit random hexadecimal token is returned once after the issuance transaction commits.
Share it manually with the intended user, together with the explicit organization ID, never by
URL/query string or real email. It is not a JWT and carries no client-side role claim.
The database stores only a 32-byte SHA-256 digest with a distinct invitation purpose and a fixed
24-hour expiry computed by SQL. No token/hash is returned by listing, recorded in audit or
intentionally logged/traced; organization request and response **body diagnostics are disabled
even in Development Debug**. HTTP responses remain private/no-store. The UI must keep the secret
ephemeral, masked, and present only at issuance/acceptance.

All invitation operations use the existing organization lock and serializable SQL transaction.
Issuance requires active issuer membership and manage members, all role IDs scoped to the
organization and all role permissions contained in the issuer's effective grants. The current
role catalogue has thirteen explicit codes, including independent own-request and notes-read grants
from LAB-07 and the own notification grant from LAB-13; the C# and SQL role-list limits allow the entire current catalogue without widening
any actor grant. Administration displays localized labels and preserves exact codes. The exact
role permission snapshot is saved. On acceptance, SQL checks the same organization lock,
expiry using fresh database time after the lock and all blocking authority reads, matching
token hash, active signed target, pending state,
issuer still active with manage members and exact current role snapshot and issuer permission
subset. An invite cannot replace existing membership, silently grant changed privileges, or
survive explicit revocation. Membership, assignments, consumption timestamp and minimal audit
are one atomic write. Concurrent acceptances of the same invitation can produce only one
success. Role changes or issuer grant revocation are evaluated at consumption, even if an HTTP
request had to wait for the organization lock.

Malformed invitation inputs return 400 `ORGANIZATION_INVITATION_INVALID`. Manage-member
denials return the normal 403/404 scoped authorization codes; a target already in the
organization returns 409 `ORGANIZATION_MEMBER_ALREADY_EXISTS` at issuance. Missing, expired,
wrong actor, consumed, revoked or invalidated invitation acceptance returns the same
404 `ORGANIZATION_INVITATION_NOT_FOUND`, never an indication of global account status.
A final expiry recheck before commit rolls back membership, consumption and audit together if
a database wait crossed the deadline. Revocation likewise requires fresh pending state and expiry
after blocking authority reads, and rolls back if the deadline passes during the write.
All nested role/permission collections serialize explicit empty arrays, never null or omitted; malformed
persistence payloads fail closed. The listed invitation state is consumed/revoked/expired/pending;
pending still requires live authorization and an unchanged role permission snapshot before admission.

In Development/CI, register a fresh fictitious recipient, copy their self-disclosed ID, sign in
as the fixture admin, issue a role containing only permissions that admin currently holds,
and securely provide the one-time token/org ID to the recipient. The recipient signs in to their
existing account and accepts through the explicit route. No additional administrator bootstrap
or email service is needed. If role permissions or issuer rights change, issue a fresh
authorized invitation rather than relying on a stale one. All business denials are Result/ROP
values; SQL THROW only propagates unexpected infrastructure failures after rollback.
