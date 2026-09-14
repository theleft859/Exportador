# Skaphe Document Exporter MVP

Estado verificado y arranque actualizado: [docs/STATUS.md](docs/STATUS.md). La versión actual usa Windows/AD, claves locales generadas y migraciones EF; consulte ese documento antes de seguir los ejemplos históricos.

Motor distribuido de exportación documental para dividir PDF indexados y procesarlos desde agentes Windows disponibles en la red corporativa.

## Objetivo

Recibir una orden de exportación vía API, consultar los registros indexados de un lote desde base de datos, generar trabajos independientes por registro y distribuirlos entre agentes que cumplan los umbrales de CPU y memoria definidos por proyecto.

El pipeline del Worker soporta:

- División de PDF por rango de páginas.
- Estructura de salida configurable mediante plantillas.
- Renombrado configurable.
- OCR opcional (`DISABLED`, `AUTO`, `ALWAYS`) mediante OCRmyPDF.
- Rotación automática, deskew y limpieza cuando se usa OCRmyPDF.
- Compresión opcional mediante Ghostscript.
- Metadata PDF embebida y metadata personalizada.
- XMP opcional mediante ExifTool.
- Conversión opcional a PDF/A-1b, PDF/A-2b o PDF/A-3b mediante Ghostscript.
- Validación PDF/A opcional mediante veraPDF.
- SHA-256 del resultado final.
- Lease/reintento automático si un agente desaparece.
- Heartbeat y telemetría de CPU/RAM de cada agente.

## Arquitectura del MVP

```text
Sistema origen
    |
    | POST /api/v1/exports
    v
Skaphe.Exporter.Api ---------------- PostgreSQL
    |                                   |
    | jobs persistentes + leases        | proyectos / exportaciones /
    |                                   | indexación / workers / auditoría
    v
Workers Windows (N equipos)
    |
    +-- CPU libre >= umbral proyecto
    +-- RAM libre >= umbral proyecto
    +-- acceso al PDF origen/NAS
    |
    v
PdfPipeline
    +-- split
    +-- OCR opcional
    +-- compresión opcional
    +-- metadata/XMP opcional
    +-- PDF/A opcional
    +-- validación
    +-- SHA-256
    v
NAS / carpeta destino
```

## Tecnologías

- .NET 10 LTS
- ASP.NET Core Minimal API
- Entity Framework Core 10
- PostgreSQL
- Angular 22.1 (Node.js 22.22.3+, 24.15+ o 26+; TypeScript 6.0)
- Worker .NET ejecutable como servicio Windows
- PDFsharp 6.2.4 para extracción de páginas y metadata PDF
- OCRmyPDF/Tesseract para OCR
- Ghostscript para compresión y PDF/A
- ExifTool para XMP
- veraPDF para validación PDF/A

## Inicio rápido

### 1. Base de datos

```powershell
docker compose up -d postgres
```

### 2. API

```powershell
cd src\Skaphe.Exporter.Api
dotnet restore
dotnet run
```

API por defecto: `http://localhost:5080`

Health:

```powershell
curl http://localhost:5080/health
```

Para los endpoints protegidos use:

```text
X-API-Key: <clave de desarrollo generada>
```

Los agentes usan:

```text
X-Worker-Key: <clave del agente>
```

### 3. Frontend

```powershell
cd src\Skaphe.Exporter.Web
npm install
npm start
```

Abra `http://localhost:4200`.

### 4. Worker

```powershell
cd src\Skaphe.Exporter.Worker
dotnet restore
dotnet run
```

La primera ejecución crea un `agent-id.txt` persistente en el directorio de datos del Worker.

## Configuración del proyecto

Ejemplo:

```json
{
  "code": "ANLA",
  "name": "ANLA Documental",
  "active": true,
  "outputRoot": "D:\\Exportaciones",
  "folderTemplate": "{EXPEDIENTE}\\{TIPO_DOCUMENTAL}",
  "fileNameTemplate": "{RADICADO}_{TIPO_DOCUMENTAL}.pdf",
  "indexSourceType": "Internal",
  "indexConnectionKey": "",
  "indexQuery": "",
  "ocrMode": "AUTO",
  "ocrLanguage": "spa",
  "autoRotate": true,
  "deskew": true,
  "clean": true,
  "compressionEnabled": false,
  "compressionProfile": "ebook",
  "pdfAProfile": "PDF/A-2b",
  "requirePdfAValidation": false,
  "embedMetadata": true,
  "embedXmp": false,
  "metadataMapJson": "{\"RADICADO\":\"Title\",\"TIPO_DOCUMENTAL\":\"Subject\",\"EXPEDIENTE\":\"Expediente\"}",
  "minCpuFreePercent": 50,
  "minRamFreePercent": 50,
  "maxWorkers": 30,
  "maxConcurrentJobsPerWorker": 1,
  "allowApiOverrides": true
}
```

## Orden de exportación

```http
POST /api/v1/exports
X-API-Key: <clave de desarrollo generada>
Content-Type: application/json
```

```json
{
  "projectId": "GUID-PROYECTO",
  "batchId": "LOTE-2026-001",
  "sourcePdfPath": "\\\\NAS\\Digitalizacion\\LOTE-2026-001.pdf",
  "options": {
    "ocrMode": null,
    "pdfAProfile": null,
    "embedMetadata": null,
    "embedXmp": null
  }
}
```

La API consulta la indexación del lote, crea una fotografía de los registros y genera los jobs.

## Fuentes de indexación

### Internal

Los registros se almacenan en `source_records`. Es útil para pruebas o cuando otro proceso ya sincroniza la indexación.

### PostgreSql / SqlServer

La configuración del proyecto define:

- `indexSourceType`
- `indexConnectionKey`
- `indexQuery`

La cadena real NO se guarda en la tabla del proyecto. Se resuelve desde configuración:

```json
"SourceConnections": {
  "ANLA_DB": "Host=...",
  "SURA_DB": "Server=..."
}
```

La consulta debe devolver estas columnas:

```text
record_key
page_start
page_end
metadata_json
```

y debe aceptar `@batchId`.

Use siempre un usuario de BD **solo lectura** para estas conexiones.

## Herramientas externas del Worker

Son opcionales. El split PDF y metadata PDF básica funcionan sin ellas.

Configure rutas en `appsettings.json`:

```json
"Tools": {
  "OcrMyPdf": "ocrmypdf",
  "Ghostscript": "gswin64c.exe",
  "ExifTool": "exiftool.exe",
  "VeraPdf": "verapdf.bat",
  "PdfADefinitionFile": "C:\\SkapheExporter\\pdfa_def.ps"
}
```

Si una función está habilitada en el proyecto y la herramienta requerida no está disponible, el job falla de forma controlada y queda registrado para reintento/diagnóstico.

## Instalación como servicio Windows

Publique primero:

```powershell
dotnet publish src\Skaphe.Exporter.Worker -c Release -r win-x64 --self-contained false -o C:\SkapheExporter\Worker
```

Luego ejecute como administrador:

```powershell
powershell -ExecutionPolicy Bypass -File scripts\install-worker-service.ps1 -BinaryPath "C:\SkapheExporter\Worker\Skaphe.Exporter.Worker.exe"
```

## Prueba rápida con datos de ejemplo

El repositorio incluye un PDF de seis páginas en `samples/input/sample-batch.pdf` y tres registros de dos páginas cada uno.

1. Cree un proyecto.
2. Use `scripts/demo-seed.ps1` para crear el proyecto DEMO, cargar los registros y solicitar la exportación (consulte `docs/STATUS.md`).
3. Solicite una exportación con `batchId = SAMPLE-001`.
4. Inicie un Worker con acceso al PDF y a la carpeta destino.

## Qué está terminado en este MVP

- Modelo de proyectos.
- CRUD de proyectos.
- Indexación interna y conectores de lectura PostgreSQL/SQL Server.
- API de órdenes de exportación.
- Snapshot de indexación.
- Cola persistente PostgreSQL.
- Leasing atómico de trabajos.
- Heartbeats y telemetría.
- Filtro por CPU/RAM disponible.
- Reencolado por lease vencido.
- Reintentos.
- Split PDF.
- OCR opcional.
- Compresión opcional.
- Metadata embebida.
- XMP opcional.
- PDF/A opcional.
- Validación PDF/A opcional.
- SHA-256.
- Dashboard web básico.
- Historial de exportaciones, jobs y agentes.

## Pendientes para producción

Consulte `docs/PROJECT_PLAN.md`. Los principales puntos son verificación de Windows/AD en el servidor, operación de secretos, firma digital, actualizador centralizado del agente, métricas Prometheus/OpenTelemetry, pruebas de carga, hardening, almacenamiento objeto/NAS abstraído, HA de API y una cola dedicada opcional para escenarios de muy alto volumen.
