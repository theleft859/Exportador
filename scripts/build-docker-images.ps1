param(
    [string]$Registry = "192.168.11.42:5000",
    [string]$Tag = "1.0.12"
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
Set-Location $root

if (-not (Get-Command docker -ErrorAction SilentlyContinue)) {
    throw 'Docker no está instalado o no está disponible en PATH.'
}

$prefix = if ([string]::IsNullOrWhiteSpace($Registry)) { 'skaphe' } else { $Registry.TrimEnd('/') + '/skaphe' }

docker build --pull -f src/Skaphe.Exporter.Api/Dockerfile -t "$prefix-exporter-api:$Tag" .
docker build --pull -f src/Skaphe.Exporter.Worker/Dockerfile -t "$prefix-exporter-worker:$Tag" .

Write-Host "Imágenes creadas:"
Write-Host "  $prefix-exporter-api:$Tag"
Write-Host "  $prefix-exporter-worker:$Tag"
