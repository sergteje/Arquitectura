# Exact quantities and money (LAB2-05)

The common numeric primitives are business-free building blocks; the laboratory's document rules and permissions remain in their owning module. No dependency, schema, ERP or currency-conversion service is introduced by this change.

- `Quantity` holds a signed Int64 number of thousandths (fixed scale 3). The default value is a valid zero.
- `Currency.FromCode` accepts exact codes EUR, USD, GBP (minor scale 2), JPY (0), KWD (3). This is an explicit, limited laboratory catalogue; it does not claim general ISO currency support.
- `Money` holds signed Int64 minor units and an immutable currency. `Add` refuses mixed currencies even if both use the same scale; no implicit FX or floating-point operation.
- Line amount = unit price in minor units × quantity in thousandths ÷ 1000, rounded to the nearest minor unit, midpoint **away from zero**, for both signs. The intermediate uses arbitrary-precision integer arithmetic; a rounded result outside the signed Int64 range returns a typed validation error. Grand totals sum already rounded line amounts and report overflow rather than wrap or truncate. This is the explicitly chosen laboratory policy, not proposed tax/accounting legislation.

## Contract for the line editor (LAB2-07 / #216)

Use JSON **strings** for exact scaled Int64 values, not JSON numbers or culture-formatted decimals. Allowed range -9223372036854775808…9223372036854775807; canonical ASCII decimal integer form (no plus, padding, leading zeros, negative zero, fraction/exponent, or whitespace).

Example in neutral EUR document:
```json
{
  "currency": "EUR",
  "quantityMilli": "1250",
  "unitPriceMinor": "799",
  "lineTotalMinor": "999",
  "totalMinor": "999"
}
```
1.250 × EUR 7.99 = EUR 9.9875 → EUR 9.99. Client may display localized formatting but sends only canonical strings; use BigInt, never JS Number for exact values. Server parses/validates with `Quantity.Parse` / `Money.Parse`, computes (never trusts client totals) with `Money.Multiply` / `Money.Add`, emits `ToWireString`. Storage may use BIGINT for scaled values and a verified currency code. Document-specific positivity, price limits, currency ownership and permissions belong to caller validation. Existing request schema, storage, and editor are unchanged; their integration is the separately tracked #216.

Stable failure codes: `SCALED_INTEGER_INVALID`, `CURRENCY_UNSUPPORTED`, `CURRENCY_MISMATCH`, `SCALED_NUMBER_OVERFLOW`. All are Results (validation errors), with no exception-based normal business flow. Unit tests cover the wire contract including values past JS safe integer, currency scale, signs, ties, intermediate overflow avoidance and final overflow, and per-line rounding.
