param(
    [Parameter(Mandatory = $true)][string]$SourceRoot,
    [Parameter(Mandatory = $true)][string]$SourceSha,
    [Parameter(Mandatory = $true)][ValidateSet("candidate", "baseline")][string]$Kind
)
$ErrorActionPreference = 'Stop'
$actual = git -C $SourceRoot rev-parse HEAD
if ($LASTEXITCODE -ne 0 -or $actual -ne $SourceSha) { throw "DACPAC source SHA mismatch" }
if ($Kind -eq "candidate" -and $SourceSha -ne $env:GITHUB_SHA) { throw "Candidate SHA mismatch" }
$directory = Join-Path $SourceRoot "Arquitectura.Database/bin/Release"
$files = @(Get-ChildItem -LiteralPath $directory -File -Filter "*.dacpac")
$database = @($files | Where-Object Name -ceq "Arquitectura.Database.dacpac")
$reference = @($files | Where-Object Name -ceq "master.dacpac")
if ($files.Count -ne 2 -or $database.Count -ne 1 -or $reference.Count -ne 1) { throw "Expected exactly the project and SDK master DACPACs" }
$prefix = if ($Kind -eq "candidate") { "database" } else { "database-baseline" }
$artifactName = "{0}-{1}-{2}" -f $prefix, $env:GITHUB_RUN_ID, $env:GITHUB_RUN_ATTEMPT
$evidence = [ordered]@{
    schemaVersion = 1
    kind = $Kind
    repository = $env:GITHUB_REPOSITORY
    event = $env:GITHUB_EVENT_NAME
    runId = $env:GITHUB_RUN_ID
    runAttempt = [int]$env:GITHUB_RUN_ATTEMPT
    candidateSha = $env:GITHUB_SHA
    sourceSha = $SourceSha
    artifactName = $artifactName
    filename = $database[0].Name
    sha256 = (Get-FileHash -LiteralPath $database[0].FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    referenceFilename = $reference[0].Name
    referenceSha256 = (Get-FileHash -LiteralPath $reference[0].FullName -Algorithm SHA256).Hash.ToLowerInvariant()
}
$evidence | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $directory "dacpac-evidence.json") -Encoding utf8
"artifact_name=$artifactName" >> $env:GITHUB_OUTPUT
Write-Host "DACPAC evidence: $Kind $SourceSha / $($evidence.sha256) / SDK master $($evidence.referenceSha256)"
