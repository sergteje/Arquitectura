# Continuous integration

The Build workflow runs the .NET 11 backend tests and React unit tests, then publishes xUnit, Cobertura and frontend JUnit reports. Coverlet.MTP is used because global.json selects Microsoft.Testing.Platform. The live integration tests are skipped unless RUN_LIVE_INTEGRATION=1.

The Integration workflow builds the SQL project using SSDT on Windows, publishes the exact PR base DACPAC to a fresh SQL Server 2022 service on Linux, inserts a disposable sentinel, upgrades with the candidate DACPAC while blocking possible data loss, verifies the sentinel survived, imports DataTable metadata, and starts Redis 7. The live tests call the actual stored procedure and the Redis cache adapter (round-trip, expiry and prefix eviction). Playwright then exercises the API and React application with the same database. Edit/delete tests use unique row fixtures with mandatory assertions; tests that pass only on retry fail CI. Reports and API logs are uploaded even on failure. The container job builds and inspects the image, then scans an exported image archive with Trivy 0.77.0 (without Docker socket access) and publishes the JSON report. The complete report is retained. Scanner/report failures and CRITICAL vulnerabilities with available fixes fail CI; unfixed vulnerabilities and lower severities remain visible for triage.

Local prerequisites: .NET SDK from global.json, Node version from package.json, SQL Server 2022 with the current DACPAC and DataTable_Metadata_Seed.sql applied to an empty database, and a disposable Redis instance. Set ConnectionStrings__DefaultConnection and Redis__Connection to those disposable services. Never point live tests at production. Run:

```sh
RUN_LIVE_INTEGRATION=1 dotnet test Arquitectura.Tests/Arquitectura.Tests.csproj --filter-trait "Category=LiveIntegration"
```

Playwright also needs the running API at VITE_API_URL and Chromium installed using npm ci and npx playwright install chromium.

Fresh development startup is covered by the deployment smoke workflow; Integration also validates an upgrade from the exact PR base (the current commit on manual runs).
