# LAB-10 — Private document lifecycle (#158)

Development and disposable CI only; no ERP data, production deployment or new package.
Validation, limits, format/content, conflicts, absence/tampering, storage/IO and expected
recovery failures return typed `ResulTus.Result`; cancellation and genuinely unexpected
programming faults remain exceptional. The low-level storage and recovery contracts
never deliberately throw to express expected failure.
The existing DataTable export file contract and its separate lifecycle/retention remain
unchanged. New neutral attachments and future report/import integrations use the private
document contract rather than public paths or export-specific recovery semantics. Other
modules use the shared `IAuthorizedDocumentReader` (current actor, fresh scoped SQL
authorization and verified stream); they must never bypass authorization via the
low-level `IPrivateDocumentFileStore`.

## API and authorization

- Server switch: `Documents:Enabled` defaults to true in Development and false outside
  Development. CI explicitly enables it when testing Production middleware. Browser
  JWT authentication required; no API key or user/organization header grants access.
- `POST /api/documents/{organizationId}?fileName=...`: raw file body, declared media type.
  Server supplies an opaque GUID and derives actor from the verified JWT. Returns 201
  with authorized status location only after SQL completion.
- `GET /api/documents/{organizationId}/{id}`: ready metadata (name, type, size, expiry).
- `GET /api/documents/{organizationId}/{id}/content`: attachment stream, no range,
  cache/no-store and nosniff; document bytes never pass through body-debug logging.
- `DELETE /api/documents/{organizationId}/{id}`: 204 after durable logical deletion;
  physical removal is retryable. After deletion/expiry, no status or download.
- All resource reads require documents.read, uploads documents.write, and deletion
  documents.delete, plus active user, organization and membership. SQL rechecks
  permissions in a serialized transaction with the same organization lock as RBAC,
  with owner+organization+storage-scope predicates. C# authorization is an early gate,
  never a reusable grant. Disclosing a file is authorized at the start of the read;
  an already active response cannot be revoked retroactively.

## File constraints and lifecycle

- 10 MiB per body measured while streaming (never trust Content-Length); fixed 64 KiB
  chunks; two-minute upload deadline; 20 outstanding rows per owner per organization
  and 100 per organization. SQL quota checks and reservation commit are atomic.
- Names are bounded 120 characters, leaf only, no slash, backslash, controls, bidi
  controls or invalid Windows name punctuation. Extension and declared MIME must
  agree. Allowed PDF (header/trailer), UTF-8 CSV without binary controls, and XLSX
  (classic ZIP, central-directory walk independently bounded to 256 entries before
  constructing ZipArchive, 64 MiB total declared expansion; required workbook/content
  types XML bounded to 1 MiB each, DTD prohibited, no macro/external-link entries,
  traversal/duplicate names rejected). These are structural checks, not malware
  scanning or spreadsheet row validation; content is never served inline.
- SQL Pending reservation first, then exclusive opaque .part file bounded write with
  SHA-256, flush, validation and atomic immutable rename to .blob. SQL completion
  refreshes permission and ownership before Ready; no file is exposed before this.
  A lost DB acknowledgment never causes unconditional file deletion. Partial writes
  are immediately removed where possible; failed cleanup is reclaimed later.
- Ready files expire after **24 hours solely for this disposable laboratory**, not a
  future business/ERP retention policy. Pending reservations expire after ten minutes.
  One background pass per minute reserves up to 50 expired/deleted metadata rows
  (five-minute retry window), removes both opaque file names, and forgets metadata
  only after removal. It also examines up to 100 aged (>1h) opaque file IDs for
  missing metadata globally (even another root's tracked ID is preserved); if SQL is
  unavailable, orphan deletion is not permitted.
- Root `Documents:Storage:RootDirectory` defaults to a dedicated local temporary
  directory. Development Compose mounts a separate private volume at
  `/app/private-documents`; no public static files or production Compose changes.
  On Unix, root must be owner-only (0700), files 0600; Windows requires a trusted
  private inherited ACL. The root and its parent must be controlled by the process
  operator, never writable by application clients or unrelated OS users.
- SQL metadata includes a stable opaque fingerprint of the normalized root path;
  distinct roots cannot claim each other's files or metadata. Keep the same root
  and mount across local restarts. Multiple hosts with the same path but separate
  volumes are not supported; use a shared storage implementation before scale-out.
- Opening a file verifies its bounded length and SHA-256 against DB metadata on the
  same open stream before returning any bytes. Missing, linked or altered files
  fail closed without disclosing their path or contents.
