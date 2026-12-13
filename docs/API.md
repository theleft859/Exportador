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

## Contrato actualizado: dominio y leases

Producción usa autenticación Windows para usuarios (véase SECURITY.md); X-API-Key solo funciona en Development explícito con una clave generada. X-Worker-Key identifica una credencial de agente configurada en Security:WorkerKeys.

Cada respuesta de lease añade leaseToken (UUID). Renew, complete y fail requieren ese mismo leaseToken además de agentId. Cada nueva asignación genera otro token. Renew y complete rechazan asignaciones vencidas; una confirmación duplicada es idempotente solamente si coinciden propietario, token, ruta, tamaño y hash.

- POST /api/v1/workers/jobs/{id}/renew: {agentId, leaseToken}.
- POST /api/v1/workers/jobs/{id}/complete: {agentId, leaseToken, outputPath, sha256, outputBytes}.
- POST /api/v1/workers/jobs/{id}/fail: {agentId, leaseToken, error, retryable}.
- POST /api/v1/jobs/{id}/retry: solo FAILED; otros estados devuelven 409. Reinicia Attempts y elimina el token anterior.
- GET /api/v1/audit: últimas 200 mutaciones auditadas.

Las entradas inválidas devuelven 400; duplicados de índices únicos, 409; agente/clave inválidos, 401; falta de permisos o un origen no autorizado para mutaciones, 403.
# Auditoría de integraciones

La API conserva cada solicitud y respuesta HTTP en `AuditEvents`, incluyendo método, ruta, actor, código HTTP, `TraceId`, duración, IP, estado de éxito y cuerpos limitados por `Audit:MaxBodyBytes`. Las claves, contraseñas, secretos y tokens se almacenan como `[REDACTED]`.

Consultar los últimos eventos:

```http
GET /api/v1/audit
```

La auditoría se controla con `Audit:Enabled` y `Audit:MaxBodyBytes`. La migración `20261209130000_ExpandAuditEvents` debe aplicarse antes de activar el registro persistente en una base existente.

