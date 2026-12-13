param([string]$Output = "$PSScriptRoot\..\artifacts\SkapheWorkerSetup-1.0.14", [string]$ToolsSource = "")
$ErrorActionPreference='Stop'; $root=Resolve-Path "$PSScriptRoot\.."; $Output=(New-Item -ItemType Directory -Force $Output).FullName; $payload=Join-Path $Output 'worker-payload'; New-Item -ItemType Directory -Force $payload | Out-Null
dotnet publish "$root\src\Skaphe.Exporter.Worker\Skaphe.Exporter.Worker.csproj" -c Release -r win-x64 --self-contained true --no-restore -p:PublishSingleFile=true -o $payload
if ([string]::IsNullOrWhiteSpace($ToolsSource)) { $ToolsSource = Join-Path $root 'artifacts\SkapheWorkerSetup-1.0.11\worker-payload\tools' }
if (-not (Test-Path $ToolsSource)) { $ToolsSource = Join-Path $root 'src\Skaphe.Exporter.Worker\tools' }
if (Test-Path $ToolsSource) { Copy-Item $ToolsSource (Join-Path $payload 'tools') -Recurse -Force } else { Write-Warning "No se encontró tools; el paquete requerirá instalar las herramientas OCR manualmente." }
Copy-Item "$root\installer\worker-settings.example.json" "$Output\worker-settings.json" -Force
Copy-Item "$root\installer\setup-ocr.ps1" "$Output\setup-ocr.ps1" -Force
dotnet publish "$root\installer\WorkerSetup\WorkerSetup.csproj" -c Release -r win-x64 --self-contained true --no-restore -o $Output
Copy-Item "$root\scripts\install-worker-service.ps1" "$Output\install-worker-service.ps1" -Force
Write-Host "Instalador generado en $Output\WorkerSetup.exe"; Write-Host "Edite worker-settings.json y ejecute WorkerSetup.exe como administrador."
