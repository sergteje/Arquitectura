# Disposable local smoke-test identity; never reuse an account or print its tokens.
$smokeId = [Guid]::NewGuid().ToString("N")
$smokeEmail = "smoke-$smokeId@example.invalid"
$smokePassword = [Guid]::NewGuid().ToString("N") + "Aa1!"

try {
    $body = @{email=$smokeEmail;password=$smokePassword;firstName="Agente";lastName="Test"} | ConvertTo-Json
    $r = Invoke-WebRequest -Uri "http://localhost:8081/api/auth/register" -Method POST -Body $body -ContentType "application/json" -ErrorAction Stop
    Write-Host "Status:" $r.StatusCode
} catch {
    Write-Host "ERROR: $($_.Exception.Message)"
    Write-Host "Status code:" $_.Exception.Response.StatusCode.value__
}