# LAB4 UI-02A — authentication, Weather and dialog presentation

Epic #267, issue #281 (partial delivery). Based on the accepted LAB3 and UI-00 #285 token interface. No new dependency and no API, validation, concurrency or session behavior change.

- Login/register/recovery uses the real shared TextField/PendingButton and a responsive, opaque card on the token canvas. At narrow widths registration names stack; theme/language and existing form submit/recovery handlers remain. Background removes animated slate/glass decoration while retaining its container/children API.
- Shared Radix Dialog and AlertDialog use a semantic card surface, viewport gutters and dynamic viewport-height limit with internal scrolling, readable titles and wrapped action rows, and accessible close target. No replacement of portal, focus trap, Escape, return/dirty handlers or action semantics. Existing wider caller sizing remains via className.
- Weather uses the existing RHF/Zod form, labels and native controls; valid input behavior and optimistic version/409/404 handling remain unchanged. FormControl references only present hint/error IDs and FormMessage localizes the real error. Existing warnings and FormStatusMessage use semantic status colors and text, not color alone.
- Password/recovery/session controls retain masked values and operation/confirmation guards. Error panel, session list and destructive actions use UI-00 tokens; no credential storage or changed request semantics.

Acceptance: RHF unit fixture tests present/absent hints, localized linked errors and clearing; real browser registration and recovery at 390×844, 768×1024, 1440×900, plus real Weather validation/dirty-confirm/password/session dialog viewport fit, short-height scrolling, current keyboard and locale cases. Existing exact CI, including UI-00 theme/contrast and all account/rowversion workflows, remains. No production, branch deletion or interim demo; final video only after all LAB4 acceptance.
