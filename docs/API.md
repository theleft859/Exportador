# API MVP

Todos los endpoints salvo `/health` requieren cabecera de seguridad.

Administración/integración:

```text
X-API-Key
```

Agentes:

```text
X-Worker-Key
```

## Proyectos

```text
GET    /api/v1/projects
GET    /api/v1/projects/{id}
POST   /api/v1/projects
PUT    /api/v1/projects/{id}
DELETE /api/v1/projects/{id}
```

El DELETE es lógico: `Active=false`.

## Indexación interna

```text
POST /api/v1/index-records
GET  /api/v1/index-records?projectId={id}&batchId={batch}
```

## Exportaciones

```text
POST /api/v1/exports
GET  /api/v1/exports
GET  /api/v1/exports/{id}
GET  /api/v1/exports/{id}/jobs
POST /api/v1/jobs/{id}/retry
```

## Agentes

```text
POST /api/v1/workers/register
POST /api/v1/workers/heartbeat
POST /api/v1/workers/lease
POST /api/v1/workers/jobs/{jobId}/complete
POST /api/v1/workers/jobs/{jobId}/fail
GET  /api/v1/workers
```

## Dashboard

```text
GET /api/v1/dashboard
```

## Respuesta de lease

El servidor entrega un snapshot suficiente para que el Worker no dependa de nuevas consultas mientras procesa:

```json
{
  "jobId": "...",
  "exportId": "...",
  "sourcePdfPath": "\\\\NAS\\...\\lote.pdf",
  "recordKey": "123",
  "pageStart": 1,
  "pageEnd": 4,
  "metadata": {},
  "project": {
    "outputRoot": "D:\\Salida",
    "folderTemplate": "{EXPEDIENTE}\\{TIPO_DOCUMENTAL}",
    "fileNameTemplate": "{RADICADO}.pdf",
    "ocrMode": "AUTO",
    "pdfAProfile": "PDF/A-2b"
  }
}
```
