add-type -AssemblyName System.Net
[System.Net.ServicePointManager]::CertificatePolicy = New-Object Object # dummy - will be overridden

# Disposable local smoke-test identity; never reuse an account or print its tokens.
$smokeId = [Guid]::NewGuid().ToString("N")
$smokeEmail = "smoke-$smokeId@example.invalid"
$smokePassword = [Guid]::NewGuid().ToString("N") + "Aa1!"

$authHeaders = @{}

# Test Register
Write-Host "=== Testing AUTH REGISTER ===" -ForegroundColor Cyan
$body = @{email=$smokeEmail;password=$smokePassword;firstName="Final";lastName="Test"} | ConvertTo-Json
try {
    $r = Invoke-WebRequest -Uri "https://localhost:44358/api/auth/register" -Method POST -Body $body -ContentType "application/json"
    Write-Host "REGISTER Status:" $r.StatusCode -ForegroundColor Green
} catch {
    Write-Host "ERROR:" $_.Exception.Message -ForegroundColor Red
}

# Test Login
Write-Host "`n=== Testing AUTH LOGIN ===" -ForegroundColor Cyan
$body = @{email=$smokeEmail;password=$smokePassword} | ConvertTo-Json
try {
    $r = Invoke-WebRequest -Uri "https://localhost:44358/api/auth/login" -Method POST -Body $body -ContentType "application/json"
    Write-Host "LOGIN Status:" $r.StatusCode -ForegroundColor Green
    $login = $r.Content | ConvertFrom-Json
    $authHeaders["Authorization"] = "Bearer $($login.accessToken)"
} catch {
    Write-Host "ERROR:" $_.Exception.Message -ForegroundColor Red
}

# Test GET weathers
Write-Host "`n=== Testing WEATHER GET ===" -ForegroundColor Cyan
try {
    $r = Invoke-WebRequest -Uri "https://localhost:44358/api/weatherforecast" -Method GET -Headers $authHeaders
    Write-Host "GET Status:" $r.StatusCode -ForegroundColor Green
    Write-Host "Content:" $r.Content
} catch {
    Write-Host "ERROR:" $_.Exception.Message -ForegroundColor Red
}

Write-Host "`nDone!" -ForegroundColor Cyan