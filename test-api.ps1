# Local development smoke: create a disposable authenticated identity and only mutate
# the newly created forecast using its exact version; never clean up an arbitrary ID.
param([string]$BaseUrl = "https://localhost:44358")
$ErrorActionPreference = 'Stop'
$smokeId = [Guid]::NewGuid().ToString("N")
$smokeEmail = "smoke-$smokeId@example.invalid"
$smokePassword = [Guid]::NewGuid().ToString("N") + "Aa1!"
$credentials = @{email=$smokeEmail;password=$smokePassword;firstName="Api";lastName="Test"} | ConvertTo-Json
$null = Invoke-RestMethod -Uri "$BaseUrl/api/auth/register" -Method POST -Body $credentials -ContentType "application/json"
$login = @{email=$smokeEmail;password=$smokePassword} | ConvertTo-Json
$auth = Invoke-RestMethod -Uri "$BaseUrl/api/auth/login" -Method POST -Body $login -ContentType "application/json"
$headers = @{ Authorization = "Bearer $($auth.accessToken)" }
$path = "$BaseUrl/api/weatherforecast"
$forecast = $null
try {
    $payload = @{date=[DateTime]::UtcNow.AddDays(1).ToString("yyyy-MM-dd");temperatureC=30;summary="Smoke-$smokeId"}
    $forecast = Invoke-RestMethod -Uri $path -Method POST -Headers $headers -Body ($payload | ConvertTo-Json) -ContentType "application/json"
    $itemPath = "$path/$($forecast.id)"
    $null = Invoke-RestMethod -Uri "${path}?page=1&pageSize=20" -Headers $headers
    $forecast = Invoke-RestMethod -Uri $itemPath -Headers $headers
    $payload.temperatureC = 25
    $payload.expectedVersion = $forecast.version
    $forecast = Invoke-RestMethod -Uri $itemPath -Method PUT -Headers $headers -Body ($payload | ConvertTo-Json) -ContentType "application/json"
    Write-Host "Weather CRUD and versioned update succeeded." -ForegroundColor Green
} finally {
    if ($null -ne $forecast) {
        $null = Invoke-RestMethod -Uri "${itemPath}?expectedVersion=$($forecast.version)" -Method DELETE -Headers $headers
    }
}
