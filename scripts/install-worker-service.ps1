param(
    [Parameter(Mandatory=$true)][string]$BinaryPath,
    [string]$ServiceName = "SkapheDocumentExportWorker"
)

$ErrorActionPreference = "Stop"
if (-not (Test-Path $BinaryPath)) { throw "No existe: $BinaryPath" }

$existing = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue
if ($existing) {
    Write-Host "El servicio ya existe. Deteniendo y recreando..."
    Stop-Service $ServiceName -Force -ErrorAction SilentlyContinue
    sc.exe delete $ServiceName | Out-Null
    Start-Sleep -Seconds 2
}

sc.exe create $ServiceName binPath= ('"' + $BinaryPath + '"') start= auto DisplayName= "Skaphe Document Export Worker" | Out-Host
sc.exe description $ServiceName "Agente distribuido para procesamiento documental Skaphe." | Out-Null
sc.exe failure $ServiceName reset= 86400 actions= restart/5000/restart/15000/restart/30000 | Out-Null
Start-Service $ServiceName
Get-Service $ServiceName
