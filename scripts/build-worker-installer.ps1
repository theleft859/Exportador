param([string]$Output = "$PSScriptRoot\..\artifacts\SkapheWorkerSetup-1.0.11")
$ErrorActionPreference='Stop'; $root=Resolve-Path "$PSScriptRoot\.."; $payload=Join-Path $Output 'worker-payload'; New-Item -ItemType Directory -Force $payload | Out-Null
dotnet publish "$root\src\Skaphe.Exporter.Worker\Skaphe.Exporter.Worker.csproj" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o $payload
Copy-Item "$root\installer\worker-settings.example.json" "$Output\worker-settings.json" -Force
dotnet publish "$root\installer\WorkerSetup\WorkerSetup.csproj" -c Release -r win-x64 --self-contained true -o $Output
Write-Host "Instalador generado en $Output\WorkerSetup.exe"; Write-Host "Edite worker-settings.json y ejecute WorkerSetup.exe como administrador."
