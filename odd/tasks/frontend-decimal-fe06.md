# LAB3 FE-06 — exact decimal draft field (partial delivery)

Issue #268 (decimal field slice; organization selects and history paging are independent). Builds on FE-03 #263. No new dependency or domain abstraction.

Two real consumers differed in domain rules: RequestLinesEditor permits point or comma, quantity scale 3, price scale according to currency and exact BIGINT conversion; CustomValueFields permits the field schema's signed/optional, canonical-point decimal, max four fractional digits. They must not share a validator or normalize each other's drafts.

DecimalField reuses TextField and narrows its public API to a controlled string value and string callback; type and input mode are fixed to text/decimal, preventing accidental native number parsing via this component. It's not a pass-through alias for date/text — the type-level exactness guarantees a meaningful shared contract. Max length, required/disabled, keyboard handlers and descriptions remain native. No conversion/formatting/filtering happens here. Group-level pricing errors are associated with the existing quantity/price controls without duplicating alerts.

Regression: both real components rendered together, exact string beyond JS safe integer, comma allowed in priced lines and rejected by field schema, optional clearing, overprecision/empty, KWD and JPY, alt-arrow focus, language switch with preserved values; the existing real browser editor verifies invalid/corrected amount description as well as schema value, exact output, paste and save. No change to calculation, domain validators, request contract or scope. Exact CI required before merge. No production actions or branch deletion.
