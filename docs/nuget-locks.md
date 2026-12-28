# Reproducible NuGet restores

The Host and Aspire AppHost are executable roots, and the backend test project is an independent test root. Each checks in its complete resolved NuGet graph and package content hashes (`packages.lock.json`). The libraries do not carry redundant lock files. `CI=true` enables locked restoration for all three roots, including GitHub Actions and the Host's container build. Test-only packages do not belong to the production executable graphs. The container restores once, with the same SDK version as `global.json`, then publishes without restoring again.

When intentionally updating `Directory.Packages.props` or changing a project/package reference, regenerate the affected lock files from the repository root using the SDK in `global.json`:

```powershell
dotnet restore Arquitectura.Cli.slnf --force-evaluate -p:RestoreLockedMode=false
dotnet restore Arquitectura.Cli.slnf --force -p:CI=true
```

Review and commit the relevant lockfile changes together with the dependency change. Do not edit resolved versions or hashes manually. Do not use `--force-evaluate` for ordinary CI or image builds. A dependency mismatch must fail with NU1004 rather than silently selecting a new version. The reusable `CI=true` property is scoped to these three root projects so that normal library restores remain supported.

`Dockerfile` pins the multi-platform SDK manifest to SDK 11.0.101. On SDK upgrades, update `global.json` and the matching verified Docker tag/digest together, then restore and validate CI. The runtime manifest is also pinned to .NET 11.0.1 (the verified digest of the 11.0 servicing tag at introduction); advance its version and digest after security servicing and compatibility checks.
