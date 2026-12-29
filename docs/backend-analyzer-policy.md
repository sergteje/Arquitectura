# Backend analyzer policy

Keep SDK warnings-as-errors and all existing ResulTus Result/ROP rules. Meziantou.Analyzer 3.0.366 is an MIT build-only analyzer, centrally pinned and private, with only `analyzers;build` assets. The consuming package graph has no additional runtime dependencies. The `None` analysis mode plus explicit `.editorconfig` opt-ins prevents an uncontrolled style-rule rollout. Generated code is not analyzed by these rules.

| Rule | Production | Tests and Testcontainers pilot |
| --- | --- | --- |
| MA0009 (regex timeout) | Error | Suggestion for synthetic fixture regexes |
| MA0040 (forward cancellation token) | Suggestion | Suggestion |
| MA0100 (await task before disposing resources) | Error | Error |
| MA0132 (no implicit conversion to DateTimeOffset) | Error | Error |
| MA0134 (observe async call results) | Error | Error |
| MA0166 (forward TimeProvider when in scope) | Error | Suggestion for real watchdogs |

Review MA0040 suggestions in context: preserve the first ROP failure rather than inserting an outer cancellation that changes the result; pass cancellation to the actual cancellable operation; keep deliberately independent postcommit/recovery handling and framework default request-abort behavior. A suggestion is not permission to ignore cancellable I/O. Tests and pilot may intentionally drain child pipes after termination.

Use TimeProvider for business time, not to simulate the real timeout of a test watchdog waiting for concurrent work. Review each watchdog and synthetic regex; do not mechanically change them. The renderer scans trusted embedded templates and encodes substituted values rather than reparsing them. Its explicit one-second regex timeout is defense in depth, not evidence of an exploitable ReDoS. Preserve the existing matching, output and error contract.

The isolated diagnostic baseline reported 57 occurrences across 29 projects (31 MA0040, 18 MA0166 watchdogs, 8 MA0009 including one production renderer and seven fixture cases); the other three selected rules produced no diagnostics. This is a point-in-time baseline, not a guarantee of application correctness. The isolated proof used compiler 5.12 and SDK 11.0.101, verified the package signature and exact lock graph, and exercised negative source controls for all six selected rules. Production error gates remain explicit; suggestions are deliberately not CI blockers.
