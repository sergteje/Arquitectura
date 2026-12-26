# LAB-11a — Neutral PDF renderer (#168)

Status: implemented for development and CI (#168), Result/ROP contract corrected in #179.
Follow-up integration in #159.

## Contract

- A stateless infrastructure renderer accepts a neutral report title, reference, date and
  rows of descriptions and signed decimal values. It calculates the total from the same
  bounded row snapshot; no module, database, network call or ERP data is involved.
- It writes A4 PDFs directly to a caller-owned writable stream, with Spanish labels,
  es-ES number/date formatting, repeating table headings and current/total page numbering.
- Limits: 500 rows; 100 title, 80 reference and 250 description UTF-16 code units; no
  empty or control-character text; values between +/-999,999,999.99 with at most two
  decimal places. Empty reports are valid. No external fonts/images are loaded by callers.
- Cancellation is checked before work, while validating/snapshotting and composing rows,
  and after native rendering. QuestPDF's synchronous native rendering cannot be forcibly
  interrupted by a cancellation token. The caller must discard temporary/partial output
  after any failure Result, exception or cancellation. The renderer does not close, rewind or own the
  stream, and does not allocate a complete PDF byte array. The library itself may buffer.
- The public render contract returns `ResulTus.Result`. Invalid arguments, text,
  snapshot counts, size/row/value limits and destination produce typed validation
  failures without starting output. Known destination IO faults produce
  `PDF_WRITE_FAILED` (fixed infrastructure error, no private exception message).
  Genuine unexpected renderer/programming faults and cancellation remain exceptional.
  The caller must handle the Result and discard partial output before publication.
- Tests exercise actual PDF bytes and detect page objects for short and multipage reports,
  plus exact typed validation/IO failures, inconsistent/mutating snapshots, stream ownership,
  exceptional fault propagation and cancellation.

## Dependency and licensing

QuestPDF 2026.9.2 is pinned centrally and restored in locked mode. For the selected
net10.0 asset (compatible with the solution's net11.0 target), the package declares
no NuGet transitive dependencies; native rendering binaries are bundled.

QuestPDF's Community License v3.0 (July 2026) is source-available, not MIT. The official
guide permits individual learning/evaluation without a revenue threshold and does not
require a separate CI license. Tests explicitly select Community for this personal
development/CI laboratory. The reusable renderer deliberately does not choose or
modify a license setting itself. The application integration (#159) must select the
appropriate license explicitly at startup; review actual licensing eligibility before
any commercial or production use. This is not a standalone PDF SDK or a production
deployment.

- Package: https://www.nuget.org/packages/QuestPDF/2026.9.2
- License selection: https://www.questpdf.com/license/guide.html
- Community terms: https://www.questpdf.com/license/community.html
