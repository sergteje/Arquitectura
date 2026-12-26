# LAB-07: explicit organization DataGrid

This is a neutral development/CI laboratory, not ERP functionality. The existing shared Weather grid remains separate.

## Authorization

- `requests.read`: all requests in the selected organization.
- `requests.read.own`: only requests created by the signed actor.
- `requests.notes.read`: independent Notes grant; no row grant by itself.
- Broad read takes precedence when both row permissions are present. No Notes grant means no Notes in metadata, projection, direct detail (null), search, filters, sorting, grouping, aggregate or exports. Create/update/import require broad read, write and Notes permission; submit's summary does not carry Notes.
- SQL uses the same organization lock as RBAC mutation, and every query filters the fixed server-owned projection before aggregation/counting. The API accepts no organization/user/mask in the body. Scoped ID values are canonical positive Int64 decimal strings, including >2^53.
- Scope snapshots are demands, not reusable grants. Preferences/views are exact-access-class partitions; a change of access class selects an empty/new partition rather than returning stale configuration. Only broad-read views can be shared, within the same organization and exact class. Stored settings are revalidated before returning them.

## Exports

Reuse existing bounded durable dispatch, worker lease and CSV/XLSX streaming. Persist immutable organization, actor and required row/Notes mask. Recheck current permissions on creation, definition, every worker page, immediately before publication, SQL completion, status and download. New grants do not widen existing exports; revoked required grants block reads and prevent successful completion. Scoped files live under a service-controlled private subdirectory and downloads derive the file name from the authorized request ID and format, never the stored path. Once bytes have been delivered, they cannot be recalled. Files and receipts retain existing bounded cleanup windows.

## Database evolution

The additive migration preserves global records with OrganizationId NULL/mask zero. Existing global procedures explicitly constrain that partition. No new library, EF or production deployment. In a real deployment ensure the private storage root ACL restricts access to the service account (owner-only subdirectory on Unix).
