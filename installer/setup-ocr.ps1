param([string]$WorkerDirectory = "C:\SkapheExporter\Worker")
$ErrorActionPreference = 'Stop'
function Find-Python {
  $candidates = @(
  "$env:ProgramFiles\Python314Full\python.exe",
  "$env:ProgramFiles\Python314\python.exe",
  "$env:LocalAppData\Programs\Python\Python314\python.exe",
  "$env:LocalAppData\Programs\Python\Python313\python.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1
  if ($candidates) { return $candidates }
  if (Get-Command py.exe -ErrorAction SilentlyContinue) {
    $launcher = (& py.exe -3.14 -c "import sys; print(sys.executable)" 2>$null)
    if ($launcher -and (Test-Path $launcher)) { return $launcher }
  }
}
$python = Find-Python
if (-not $python) {
  if (-not (Get-Command winget -ErrorAction SilentlyContinue)) { throw 'No se encontró Python 3.14 ni winget. Instale App Installer de Microsoft y vuelva a ejecutar el instalador.' }
  Write-Host 'Python 3.14 no está instalado. Instalándolo para todos los usuarios...'
  & winget install --id Python.Python.3.14 --scope machine --silent --accept-package-agreements --accept-source-agreements
  if ($LASTEXITCODE -ne 0) { throw "La instalación de Python falló con código $LASTEXITCODE." }
  Start-Sleep -Seconds 3
  $python = Find-Python
}
if (-not $python -or -not (Test-Path $python)) { throw 'No se encontró Python 3.14. Instálelo para todos los usuarios y vuelva a ejecutar este script.' }
$env:PYTHONHOME = $null
$env:PYTHONPATH = $null
$venv = Join-Path $WorkerDirectory 'tools\ocrmypdf\venv'
if (Test-Path $venv) { Remove-Item $venv -Recurse -Force }
& $python -m venv $venv
& (Join-Path $venv 'Scripts\python.exe') -m pip install --upgrade pip
& (Join-Path $venv 'Scripts\python.exe') -m pip install ocrmypdf
Write-Host "OCRmyPDF instalado en $venv"
