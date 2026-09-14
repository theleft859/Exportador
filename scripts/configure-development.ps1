param([Parameter(Mandatory=$true)][string]$ConnectionString)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$apiPath = Join-Path $root 'src/Skaphe.Exporter.Api/appsettings.Local.json'
$workerPath = Join-Path $root 'src/Skaphe.Exporter.Worker/appsettings.Local.json'
if ((Test-Path $apiPath) -or (Test-Path $workerPath)) { throw 'Ya existe configuración local. No se sobrescriben ni rotan secretos automáticamente.' }
$apiKey = [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
$workerKey = [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
@{ ConnectionStrings=@{Default=$ConnectionString}; Security=@{Mode='Development';ApiKey=$apiKey;WorkerKey=$workerKey}; Database=@{ApplyMigrations=$true} } |
    ConvertTo-Json -Depth 8 | Set-Content $apiPath
@{ Api=@{WorkerKey=$workerKey}; Agent=@{DataDirectory=(Join-Path $root '.local/worker')} } |
    ConvertTo-Json -Depth 8 | Set-Content $workerPath
Write-Host 'Configuración local creada. No se imprimieron las claves.'
