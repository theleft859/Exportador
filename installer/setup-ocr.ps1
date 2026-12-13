param([string]$WorkerDirectory = "C:\SkapheExporter\Worker")
$ErrorActionPreference = 'Stop'
$python = @(
  "$env:ProgramFiles\Python314Full\python.exe",
  "$env:ProgramFiles\Python314\python.exe",
  "$env:LocalAppData\Programs\Python\Python314\python.exe",
  "$env:LocalAppData\Programs\Python\Python313\python.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $python) { $python = (& py -3.14 -c "import sys; print(sys.executable)" 2>$null) }
if (-not $python -or -not (Test-Path $python)) { throw 'No se encontró Python 3.14. Instálelo para todos los usuarios y vuelva a ejecutar este script.' }
$venv = Join-Path $WorkerDirectory 'tools\ocrmypdf\venv'
if (Test-Path $venv) { Remove-Item $venv -Recurse -Force }
& $python -m venv $venv
& (Join-Path $venv 'Scripts\python.exe') -m pip install --upgrade pip
& (Join-Path $venv 'Scripts\python.exe') -m pip install ocrmypdf
Write-Host "OCRmyPDF instalado en $venv"
