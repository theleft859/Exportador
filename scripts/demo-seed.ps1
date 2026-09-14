param(
    [string]$ApiUrl = "http://localhost:5080",
    [Parameter(Mandatory=$true)][string]$ApiKey,
    [Parameter(Mandatory=$true)][string]$SamplePdfPath,
    [Parameter(Mandatory=$true)][string]$OutputRoot
)

$ErrorActionPreference = "Stop"
$headers = @{ "X-API-Key" = $ApiKey }

$project = @{
    code = "DEMO"
    name = "Proyecto demostración"
    active = $true
    outputRoot = $OutputRoot
    folderTemplate = "{EXPEDIENTE}\{TIPO_DOCUMENTAL}"
    fileNameTemplate = "{RADICADO}_{TIPO_DOCUMENTAL}.pdf"
    indexSourceType = "Internal"
    indexConnectionKey = ""
    indexQuery = ""
    ocrMode = "DISABLED"
    ocrLanguage = "spa"
    autoRotate = $true
    deskew = $true
    clean = $true
    compressionEnabled = $false
    compressionProfile = "ebook"
    pdfAProfile = "NONE"
    requirePdfAValidation = $false
    embedMetadata = $true
    embedXmp = $false
    metadataMapJson = '{"RADICADO":"Title","TIPO_DOCUMENTAL":"Subject","EXPEDIENTE":"Expediente"}'
    minCpuFreePercent = 50
    minRamFreePercent = 50
    maxWorkers = 30
    maxConcurrentJobsPerWorker = 1
    allowApiOverrides = $true
} | ConvertTo-Json

try {
    $p = Invoke-RestMethod -Method Post -Uri "$ApiUrl/api/v1/projects" -Headers $headers -ContentType "application/json" -Body $project
} catch {
    $existing = Invoke-RestMethod -Method Get -Uri "$ApiUrl/api/v1/projects" -Headers $headers
    $p = $existing | Where-Object { $_.code -eq "DEMO" } | Select-Object -First 1
    if (-not $p) { throw }
}

$records = @(
    @{ recordKey="DOC-001"; pageStart=1; pageEnd=2; metadata=@{ EXPEDIENTE="EXP-100"; TIPO_DOCUMENTAL="FACTURA"; RADICADO="FAC-001" } },
    @{ recordKey="DOC-002"; pageStart=3; pageEnd=4; metadata=@{ EXPEDIENTE="EXP-100"; TIPO_DOCUMENTAL="CONTRATO"; RADICADO="CTR-001" } },
    @{ recordKey="DOC-003"; pageStart=5; pageEnd=6; metadata=@{ EXPEDIENTE="EXP-200"; TIPO_DOCUMENTAL="RESOLUCION"; RADICADO="RES-001" } }
)

foreach ($r in $records) {
    $body = @{ projectId=$p.id; batchId="SAMPLE-001"; recordKey=$r.recordKey; pageStart=$r.pageStart; pageEnd=$r.pageEnd; metadata=$r.metadata } | ConvertTo-Json -Depth 5
    Invoke-RestMethod -Method Post -Uri "$ApiUrl/api/v1/index-records" -Headers $headers -ContentType "application/json" -Body $body | Out-Null
}

$exportBody = @{ projectId=$p.id; batchId="SAMPLE-001"; sourcePdfPath=$SamplePdfPath; options=$null } | ConvertTo-Json
$export = Invoke-RestMethod -Method Post -Uri "$ApiUrl/api/v1/exports" -Headers $headers -ContentType "application/json" -Body $exportBody

Write-Host "Proyecto:" $p.id
Write-Host "Exportación:" $export.id
Write-Host "Inicie uno o más Workers con acceso a:" $SamplePdfPath
