# LAB-12: scoped import workflow UI

The neutral request import panel is mounted only inside a verified organization UI
lease. Its combined upload/preview/commit workflow requires the exact document write/read
and requests read/write plus `requests.notes.read` grants (LAB-07). The server independently reauthorizes
each step and the actual record writes.

The user chooses a CSV or XLSX file (maximum 10 MiB and 500 rows; fixed machine headers
Subject, Notes, Line). The browser sends the raw file to the private document endpoint
with URL-encoded name and explicit media type, never evaluates it or parses formulas.
Each step returns a typed Result for expected HTTP/validation failures; transport
exceptions and cancellation use the technical boundary. Every request uses the lease
and combined abort signal; late responses or errors cannot update another scope.

The server returns the private document ID and then its immutable preview. The review
shows physical row/worksheet, original text, localized issue codes, counts, expiry,
and checksum. User values and machine field/code/identifier values are not translated.
A blocked preview cannot be committed. Only a separate explicit confirmation submits
the immutable preview identifier (no row payload). The UI never retries writes
automatically. If a commit outcome is unconfirmed, it offers checking the same preview
or explicitly retrying exactly the same ID; it does not offer a fresh upload until
the outcome is known or the source is unavailable. The server returns the same
receipt for an accepted replay. A locally cancelled upload/preview stops waiting;
a private source that was already uploaded may expire. A write already submitted
cannot promise cancellation. Changing organization or session aborts and unmounts
the entire workflow; no source or preview data are persisted.

Commit success displays the server receipt and refreshes only the current scoped
LabRequests list/grid query partitions (all languages); Weather remains global.

## Validation

Isolated tests exercise raw file transport, canonical IDs, typed HTTP denials,
response validation, literal text including formula-like strings, incompatible files,
row errors/warnings, explicit confirmation, duplicate-click prevention, obsolete
response cancellation and retry of the same immutable preview after unconfirmed
transport. Backend #160 supplies actual CSV/XLSX readers, private source/preview storage,
authorization, atomic commit and idempotency. The real browser fixture must exercise
that integrated backend in disposable development/CI SQL; no production data or
application admission backdoor.

When the organization has active required custom fields, the fixed CSV/XLSX template cannot provide them. Commit of an uncommitted preview returns HTTP 409 `LAB_IMPORT_CUSTOM_FIELDS_REQUIRED`, without inserting requests or a receipt. The editor supports the full typed values; optional fields may remain absent. A valid authorized replay of an already committed preview remains identical and does not insert again.
