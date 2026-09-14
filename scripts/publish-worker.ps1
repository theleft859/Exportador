param(
  [string]$Output = "C:\SkapheExporter\Worker"
)
$ErrorActionPreference = "Stop"
dotnet publish "$PSScriptRoot\..\src\Skaphe.Exporter.Worker\Skaphe.Exporter.Worker.csproj" -c Release -r win-x64 --self-contained false -o $Output
Write-Host "Worker publicado en $Output"
Write-Host "Ajuste appsettings.json y luego ejecute install-worker-service.ps1 como administrador."
