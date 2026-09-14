param([string]$ServiceName = "SkapheDocumentExportWorker")
$svc = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue
if ($svc) {
    Stop-Service $ServiceName -Force -ErrorAction SilentlyContinue
    sc.exe delete $ServiceName | Out-Host
} else {
    Write-Host "El servicio no existe."
}
