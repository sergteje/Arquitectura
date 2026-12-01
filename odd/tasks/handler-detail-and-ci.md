# Generic detail for unhandled exceptions, and a CI workflow

Branch `fix/handler-detail-and-ci`, base `master` @ `bd305e5`. Runner: `dotnet test`. Delivery: single PR.

## Specs

- **S1** — An exception the handler does not classify answers 500 with the fixed detail
  `An unexpected error occurred.` and the extension `code: INTERNAL_ERROR`. The exception, its message
  included, still reaches the log through `LogError(exception, ...)`.
- **S2** — The exceptions the handler maps to a client error keep their message in `detail`, because that
  text is deliberate API feedback: `ArgumentException`/`BadHttpRequestException`/`ValidationException`
  400, `KeyNotFoundException` 404, `UnauthorizedAccessException` 401, `InvalidOperationException` 409.
  A `ValidationException` joins its failures with `"; "`.
- **S3** — `.github/workflows/build.yml` builds `Arquitectura.Cli.slnf -c Release` and runs
  `Arquitectura.Tests` on every push and pull request to `master`, on `windows-latest`, with the SDK from
  `global.json` and a NuGet cache keyed on `Directory.Packages.props`. The SQL project and the React
  client stay outside the workflow, matching the solution filter the repository already uses for the CLI.
- **S4** — Documentation stays at parity: `TECHNICAL_DEBT.md` records the fix under Resolved,
  `ENDPOINT_INVENTORY.md` states the 500 body, and `AGENTS.md` names the workflow in its testing section.

## Tasks

| ID | Specs | Route | Status | Evidence |
|----|-------|-------|--------|----------|
| T1 | S1, S2 | inline | done | RED `UnexpectedException_ShouldHideTheMessageAndKeepFiveHundred` (detail was the exception message), GREEN 3/3 |
| T2 | S3 | inline | done | workflow written; `Arquitectura.Cli.slnf` includes the test project, so `--no-build` is valid |
| T3 | S4 | inline | done | `TECHNICAL_DEBT.md`, `ENDPOINT_INVENTORY.md`, `AGENTS.md` |

## Log

- **L1** — User: "Dale" answering the assistant's offer, then "Mergear el #7 y seguir" when asked what the
  short reply covered. PR #7 merged to `master` as `bd305e5`; this branch starts there.
- **L2** — Decision: the fix is limited to the `_ =>` arm of the `detail` switch. The 4xx messages are
  not a leak but the API's contract, and `ValidationException` is rendered by the endpoint path anyway.
- **L3** — Decision: the workflow mirrors what the repository already does from the CLI
  (`Arquitectura.Cli.slnf`), instead of building the full solution: the SQL project needs SSDT or
  `sqlpackage`, and the esproj needs Node.
- **L4** — Evidence: focused filter green; full suite 108/108; build 0 warnings, 0 errors.
- **L5** — Independent verification (fresh read-only agent, baseline `bd305e5`): S1-S4 PASS, no blockers.
  It restored the baseline handler in a scratch copy and observed the leak (the 500 detail carried the
  exception message) while every 4xx probe still passed, proving the change is what fixes it and that no
  client-mapped arm moved. Its probes were folded into `GlobalExceptionHandlerTests`: the log entry must
  hold the same exception instance with its message, and a theory pins status, code and message for all
  six mapped exceptions.
- **L6** — Evidence from the hosted runner: the `Build` workflow on PR #8 completed green in 2m57s
  (`Build (Release)` and `Test (Release)`), which also proves that `actions/checkout@v7` and
  `actions/setup-dotnet@v6` resolve and that the pinned SDK installs. The workflow did not appear on the
  pull request's first event; it ran on the next push to the branch, so a brand-new workflow file only
  starts reporting after it exists on the remote. `workflow_dispatch` was added for a manual run.
