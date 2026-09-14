# Seguridad

## MVP

- API Key separada para consumidores/administradores.
- Worker Key separada para agentes.
- cadenas de conexión de fuentes externas fuera de la BD de proyectos.
- consultas externas parametrizadas con `@batchId`.
- salida saneada para impedir `..` y caracteres inválidos en nombres.
- Worker solo ejecuta herramientas configuradas por ruta del administrador.
- SHA-256 del resultado.

## Producción

- OIDC + RBAC.
- mTLS por Worker.
- rotación de credenciales.
- Vault/Secret Manager.
- Windows Service con cuenta de servicio de privilegio mínimo.
- ACL del NAS por proyecto.
- firma de artefactos del Worker.
- lista permitida de rutas raíz.
- validación estricta de callback URLs.
- protección SSRF.
- rate limiting.
- auditoría de cambios de configuración.
- cifrado en tránsito y en reposo.

## Bases externas

El usuario de base de datos utilizado por un proyecto debe ser solo lectura y limitarse al esquema/tablas necesarios. La consulta del proyecto es configuración privilegiada y solo debe poder ser modificada por administradores.
