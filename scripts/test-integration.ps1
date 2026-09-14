param(
    [string]$Python = 'python',
    [string]$Psql = 'C:/Program Files/PostgreSQL/18/bin/psql.exe'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$cfg = Get-Content "$root/src/Skaphe.Exporter.Api/appsettings.Local.json" -Raw | ConvertFrom-Json
$database = 'skaphe_regression_' + [Guid]::NewGuid().ToString('N')
$names = @('ConnectionStrings__Default','ASPNETCORE_ENVIRONMENT','TEST_DATABASE','TEST_API_KEY','TEST_WORKER_KEY','TEST_PSQL','PGPASSWORD','TEST_API_URL')
$saved = @{}
foreach ($name in $names) { $saved[$name] = [Environment]::GetEnvironmentVariable($name) }
try {
    $connection = $cfg.ConnectionStrings.Default
    $env:ConnectionStrings__Default = $connection -replace 'Database=[^;]*', "Database=$database"
    $env:ASPNETCORE_ENVIRONMENT = 'Development'
    $env:TEST_DATABASE = $database
    $env:TEST_API_KEY = $cfg.Security.ApiKey
    $env:TEST_WORKER_KEY = $cfg.Security.WorkerKey
    $env:TEST_PSQL = $Psql
    $env:TEST_API_URL = 'http://localhost:5081'
    $env:PGPASSWORD = ([regex]::Match($connection, 'Password=([^;]*)')).Groups[1].Value
    $apiDll = "$root/src/Skaphe.Exporter.Api/bin/Debug/net10.0/Skaphe.Exporter.Api.dll"
    $process = Start-Process dotnet -ArgumentList @('"' + $apiDll + '"', '--urls=http://localhost:5081', '--Scheduler:ReaperIntervalSeconds=1', '--Logging:LogLevel:Default=Warning', '--Logging:EventLog:LogLevel:Default=None') -WorkingDirectory "$root/src/Skaphe.Exporter.Api" -WindowStyle Hidden -PassThru -RedirectStandardOutput "$root/.local/integration-api.log" -RedirectStandardError "$root/.local/integration-api.error.log"
    $ready = $false
    for ($i=0; $i -lt 30; $i++) {
        if ($process.HasExited) { throw 'La API de pruebas no arrancó. Revise .local/integration-api.error.log.' }
        try { Invoke-RestMethod "$env:TEST_API_URL/health" | Out-Null; $ready = $true; break } catch { Start-Sleep -Milliseconds 500 }
    }
    if (-not $ready) { throw 'La API de pruebas no respondió.' }
    & $Python "$root/tests/integration_api.py"
    if ($LASTEXITCODE -ne 0) { throw 'Falló la regresión de integración.' }
    Write-Host "Regresión correcta. Base aislada conservada: $database"
} finally {
    if ($process -and -not $process.HasExited) { Stop-Process -Id $process.Id }
    foreach ($name in $names) { [Environment]::SetEnvironmentVariable($name, $saved[$name]) }
}
