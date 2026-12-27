# LAB4 UI-02C — request document, lines and custom field forms

Epic #267, partial issue #281. Stack on UI-02A #287 shared dialog/field behavior with UI-00 #285 tokens. Real LAB3 editor, domain draft semantics, server permissions, optimistic versions, schema CAS and unconfirmed receipts remain untouched.

- Document header shows exact ID/number, readable state with stable enum-derived semantic tone and actual updated timestamp. Subject/notes, actions/status and errors use existing fields/native controls and semantic surfaces; preserve dirty guard and scope.
- RequestLinesEditor uses existing TextField/SelectField/DecimalField. Native IDs and keyboard navigation preserved, exact string decimal and owner-specific scales/validators unchanged. Linked group text and pricing errors, numeric tabular alignment, wrapped action rows, accessible icon move controls, exact totals and paste preview; no number conversion or new generic editor.
- Custom schema/values use existing controlled fields and responsive native controls, exact option/field identities and independent validator. Invalid label and group messages are accessible, uncertainty/limit remain explicit; no request/mutation or workflow change.
- Real existing master/detail E2E adds schema and record dialogs at 390×844, 768×1024, 1440×900, horizontal fit and vertical-scroll bounds, linked invalid-label/line/amount descriptions, preserved draft/option/decimal/date/false values and exact totals. Restore initial viewport and run original real save, paste, dirty, audit and isolation assertions.

No overlap with workflow/trace/history/workspace shells, new dependency, production, branch deletion or intermediate demo. Exact CI after retarget. #281 only closes after UI-02A/B/C accepted.
