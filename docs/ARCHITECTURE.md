# Arquitectura

## Principios

1. El servidor central orquesta; los equipos de usuario procesan solo cuando están disponibles.
2. Ningún job depende de memoria del servidor: todos los estados críticos viven en PostgreSQL.
3. La indexación se fotografía al crear una exportación para preservar trazabilidad.
4. El Worker es idempotente: un registro terminado no se reprocesa salvo una nueva exportación o un reproceso explícito.
5. Las rutas, nombres, OCR, PDF/A y metadata son reglas del proyecto.
6. Los secretos de las bases externas se referencian por nombre y no se almacenan en la configuración del proyecto.

## Componentes

### Skaphe.Exporter.Api

Responsable de:

- Proyectos.
- Conectores de indexación.
- Exportaciones.
- Jobs.
- Leasing.
- Registro/heartbeat de agentes.
- Reintentos y recuperación de leases vencidos.
- Dashboard.

### Skaphe.Exporter.Worker

Responsable de:

- Medir CPU/RAM.
- Registrarse y enviar heartbeat.
- Pedir trabajo solo cuando está disponible.
- Ejecutar el pipeline documental.
- Reportar resultado, hash, tamaño y errores.

### Skaphe.Exporter.Web

Consola operativa para:

- Crear y editar proyectos.
- Ver exportaciones.
- Ver progreso y errores.
- Ver agentes y recursos.
- Reintentar jobs fallidos.

## Estados

### Exportación

```text
QUEUED -> PROCESSING -> COMPLETED
                    \-> COMPLETED_WITH_ERRORS
                    \-> FAILED
```

### Job

```text
PENDING -> LEASED -> COMPLETED
                 \-> PENDING (reintento / lease vencido)
                 \-> FAILED
```

### Worker

```text
AVAILABLE
BUSY
RESOURCE_PRESSURE
OFFLINE
DISABLED
ERROR
```

## Lease

Un job asignado queda bloqueado para un agente durante un periodo corto. El Worker renueva su presencia mediante heartbeat. Si el job no finaliza antes del vencimiento y el agente desaparece, un servicio de recuperación devuelve el job a `PENDING` hasta alcanzar el máximo de intentos.

## Recursos

Para que un agente reciba un job:

```text
CPU libre del agente >= MinCpuFreePercent del proyecto
RAM libre del agente >= MinRamFreePercent del proyecto
agente.Enabled == true
jobs actuales < MaxConcurrentJobsPerWorker
workers activos del proyecto < MaxWorkers
```

En el MVP `MaxWorkers` se aplica de forma aproximada por jobs arrendados. En producción debe reforzarse con una reserva transaccional por proyecto.

## Almacenamiento

El MVP usa rutas visibles por el Worker (locales o UNC). En producción se recomienda abstraer almacenamiento mediante `IStorageProvider` para admitir:

- NAS/SMB.
- S3/MinIO.
- Azure Blob.
- almacenamiento temporal local con subida posterior.

## Seguridad

MVP:

- API Key para integraciones/administración.
- Worker Key para agentes.
- conexiones externas referenciadas por clave.

Producción:

- Authentik/Entra ID/OIDC.
- RBAC.
- certificados por agente o mTLS.
- Vault/Secret Manager.
- firma de binarios.
- TLS obligatorio.

## Revisión de consistencia (septiembre de 2026)

Las mutaciones HTTP y el reaper comparten una transacción con pg_advisory_xact_lock, incluyendo lecturas de límites y escritura del resultado. La reserva no depende de memoria ni de un bloqueo exclusivo de una instancia .NET. Los GET permanecen concurrentes. Esto sustituye la limitación aproximada de MaxWorkers del diseño original, con el coste de serializar mutaciones del MVP.

Cada asignación tiene LeaseToken y vencimiento; la renovación y las respuestas se validan contra ambos. La exportación guarda ProjectSnapshotJson además de los registros, y el lease usa esas opciones congeladas. Active del proyecto vigente sigue siendo un interruptor operativo para impedir nuevas asignaciones.

El Worker publica bytes preparados y un recibo durable en la carpeta de salida, protegido con exclusión de archivo. Un reintento recupera los mismos bytes en lugar de regenerar fechas e identificadores PDF. No se sobrescriben destinos sin recibo o con otra huella.

Persistencia administrada por migraciones EF. Autenticación corporativa implementada con Windows Negotiate y grupos, en lugar del OIDC contemplado inicialmente, según el requisito del usuario.
