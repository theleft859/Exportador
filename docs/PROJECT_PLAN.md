# Plan completo del proyecto

## Visión

Construir una plataforma corporativa de exportación documental multiproyecto que transforme PDF indexados en documentos individuales mediante procesamiento distribuido oportunista sobre equipos de la empresa, preservando la experiencia del usuario final y garantizando trazabilidad, integridad y reproducibilidad.

## Alcance funcional objetivo

### Configuración multiproyecto

- Código/nombre/estado.
- fuente de indexación.
- plantillas de carpeta y archivo.
- variables por metadata.
- OCR por proyecto.
- PDF/A por proyecto.
- metadata/XMP.
- compresión.
- rotación/deskew/clean.
- límites de CPU/RAM.
- máximos de workers y concurrencia.
- reglas de validación.
- posibilidad de override por API.

### Ingreso de órdenes

- REST API versionada.
- idempotency key.
- prioridad.
- lote/proceso/documento.
- callback/webhook.
- consulta de estado.
- cancelación controlada.

### Motor distribuido

- registro de agentes.
- heartbeat.
- telemetría.
- scheduler.
- leases.
- reintentos.
- recuperación ante apagados.
- throttling por recursos.
- priorización.
- exclusión de equipos críticos.
- ventanas horarias.

### Motor PDF

- split por rangos.
- agrupación de páginas no contiguas (fase posterior al MVP).
- OCR.
- auto-rotación.
- deskew.
- limpieza.
- compresión.
- metadata PDF.
- XMP.
- PDF/A 1b/2b/3b.
- validación veraPDF.
- SHA-256.
- detección de PDF corrupto.
- futura firma digital.
- futura eliminación de hojas en blanco.

### Operación

- dashboard.
- exportaciones.
- jobs.
- agentes.
- errores.
- reproceso.
- auditoría.
- métricas.
- logs correlacionados.

## Roadmap

### Sprint 0 — Diseño y estándares

Entregables:

- arquitectura lógica/física.
- convenciones API.
- modelo de datos.
- estados.
- política de seguridad.
- catálogo de errores.
- política de logging.

Estado: **incluido en este repositorio**.

### Sprint 1 — Core y proyectos

- API .NET 10.
- PostgreSQL.
- CRUD proyectos.
- configuración de plantillas.
- flags OCR/PDF-A/metadata.
- límites de recursos.

Estado MVP: **implementado**.

### Sprint 2 — Indexación y orden API

- indexación interna.
- PostgreSQL externo.
- SQL Server externo.
- snapshot de registros.
- generación de jobs.

Estado MVP: **implementado**.

### Sprint 3 — Agente distribuido

- Worker .NET.
- registro.
- heartbeat.
- CPU/RAM.
- lease.
- reintentos.
- recuperación de lease.
- servicio Windows.

Estado MVP: **implementado**.

### Sprint 4 — Pipeline documental

- split.
- naming/folders.
- metadata PDF.
- XMP.
- OCR.
- PDF/A.
- veraPDF.
- compresión.
- SHA-256.

Estado MVP: **implementado**, con dependencias externas configurables para OCR/PDF-A/XMP/validación.

### Sprint 5 — Consola operativa

- dashboard.
- proyectos.
- exportaciones.
- agentes.
- fallos/reintentos.

Estado MVP: **implementado en versión inicial Angular**.

### Sprint 6 — Seguridad empresarial

Pendiente producción:

- OIDC con Authentik/Entra ID.
- RBAC: Admin, Operador, Auditor, Integración.
- mTLS/certificado de agente.
- secretos en Vault.
- TLS.
- hardening.
- auditoría inmutable.

### Sprint 7 — Escala y resiliencia

Pendiente producción:

- RabbitMQ opcional para > cientos de miles de jobs.
- API en HA.
- scheduler distribuido.
- Redis opcional para presencia/cache.
- object storage.
- backpressure.
- prioridad por proyecto.
- afinidad por NAS/sede.
- quotas.

### Sprint 8 — Funciones documentales avanzadas

- páginas no contiguas.
- eliminación inteligente de páginas en blanco.
- códigos de barras/QR.
- detección de separadores.
- firmas digitales.
- sellado de tiempo.
- perfiles de preservación.
- validaciones archivísticas.

### Sprint 9 — Operabilidad

- OpenTelemetry.
- Prometheus/Grafana.
- integración Zabbix.
- dashboards SLA.
- alertas.
- diagnóstico remoto de agente.
- actualizador automático firmado.

### Sprint 10 — QA y producción

- unit tests >80% en core.
- integración API/DB.
- pruebas PDF golden files.
- carga y estrés.
- caos: apagar Workers durante job.
- pruebas de NAS intermitente.
- seguridad SAST/DAST/SCA.
- UAT.
- runbooks.
- DRP.

## Criterios de aceptación del MVP

1. Crear un proyecto con plantillas y opciones PDF.
2. Registrar indexación de un lote en BD o leerla de una BD externa.
3. Recibir la orden vía API.
4. Generar N jobs.
5. Registrar al menos dos Workers.
6. Negar jobs a un Worker que no cumpla CPU/RAM.
7. Procesar un job en un Worker elegible.
8. Dividir correctamente las páginas.
9. Generar ruta/nombre por metadata.
10. Incrustar metadata cuando está habilitada.
11. Ejecutar OCR/PDF-A cuando se configuran herramientas.
12. Calcular SHA-256.
13. Reportar `COMPLETED`.
14. Reencolar un lease vencido.
15. Mostrar progreso en dashboard.

## Decisiones para producción

### Cola

El MVP usa PostgreSQL como cola persistente. Es suficiente para validar funcionalidad y volúmenes moderados. Se recomienda RabbitMQ cuando el volumen, prioridad, fan-out o desacoplamiento requieran una infraestructura de mensajería dedicada.

### PDF/A

No se debe considerar válido un PDF únicamente porque Ghostscript terminó sin error. Para proyectos archivísticos, active `requirePdfAValidation` y configure veraPDF.

### Equipos de usuario

Valor inicial recomendado:

```text
CPU libre mínima: 50 %
RAM libre mínima: 50 %
Jobs por Worker: 1
```

En producción se recomienda usar promedio de CPU de 60 segundos y añadir detección de actividad del usuario. El MVP ya toma muestras y solo solicita nuevo trabajo cuando supera el umbral; la detección de inactividad humana queda para Sprint 7/9.

## Revisión posterior al MVP
Los nueve hallazgos del diagnóstico inicial se implementaron y verificaron según docs/STATUS.md. Seguridad corporativa cambió de OIDC a Windows Negotiate por requisito del usuario. La suite automatizada y las migraciones EF ya forman parte del repositorio; la certificación del entorno AD/NAS y el despliegue productivo siguen siendo actividades de infraestructura.
