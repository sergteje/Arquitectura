# LAB2-09 Operational indicators (#218)

An explicit whole-organization view, but only of requests admitted by the current broad/own row access.
The verified scoped DataGrid SQL endpoint groups by State and calculates count at the database, rather
than counting browser rows. It rejects over-budget aggregation without partial data. Filter by inclusive
UTC created date period; activity is the count of requests whose latest update is in the UTC period.
These are operational metrics, not accounting. Pending approval is submitted-state count, not a grant
to approve. Jobs totalCount uses the existing exact owner-scoped jobs read model, all visible statuses,
unrelated to creation-period filter. The state and period drill-down uses the exact same server filter
descriptor in a separate non-persistent scoped DataGrid; it never replaces saved grid preferences.

Branch/center selection is not implicitly a read grant: this dashboard is labeled organization-wide.
A future contextual filter must be supported by both SQL grid and metric before being offered. No new
dependencies or custom SQL security path.
