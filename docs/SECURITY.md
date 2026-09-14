# Seguridad, dominio y secretos

## Usuarios de dominio

La API usa Microsoft.AspNetCore.Authentication.Negotiate. Los grupos configurados son:

- SKAPHE\Expor_Admin: lectura y administración completa.
- SKAPHE\Expor_Oper: lectura, indexación, órdenes y reintentos; no modifica proyectos ni habilita agentes.
- SKAPHE\Expor_Audit: solo lectura.

El prefijo SKAPHE se tomó del dominio del equipo. Cambiar Security:Groups si el servidor usa otro dominio. Los grupos deben existir y el usuario debe pertenecer a ellos; el código no crea ni modifica Active Directory.

Producción rechaza HTTP y el modo Development. Configure HTTPS en Kestrel o despliegue en IIS con Windows Authentication y el hosting bundle .NET. El navegador debe permitir autenticación integrada para el origen corporativo. En Kestrel/Negotiate no use un proxy que reutilice conexiones autenticadas entre usuarios. Preferir consola y API en el mismo origen.

El frontend envía credenciales de Windows. No solicita ni almacena contraseñas del dominio. El campo de clave manual es solo para desarrollo y usa sessionStorage; el proxy local evita necesitar ese campo.

## Configuración obligatoria del servidor

Proveer mediante variables de entorno o una fuente de secretos de la organización:

- ConnectionStrings__Default: conexión PostgreSQL del servicio, con privilegios mínimos.
- Security__Mode=Windows (valor predeterminado).
- Security__AllowedOrigins__0=https://exportador.empresa.example: lista explícita de orígenes, sin comodines.
- Security__AllowedSourceRoots__0=\\NAS\Entrada y Security__AllowedOutputRoots__0=\\NAS\Salida: raíces autorizadas. Vacías en modo Windows rechazan nuevas rutas.
- Security__WorkerKeys__ID_AGENTE: secreto aleatorio único de al menos 32 caracteres por agente. Los IDs no deben contener ':' porque es separador de configuración.
- Database__ApplyMigrations=false en operación normal. Aplicar migraciones con una identidad de despliegue y copia de seguridad.

En cada Worker: Agent__Id=ID_AGENTE, Api__BaseUrl=https://servidor, Api__WorkerKey=<secreto propio>. El agente no puede reportar otro AgentId que el asociado a su clave. En producción requiere ID explícito, clave e HTTPS. Ejecutarlo con cuenta dedicada y permisos mínimos sobre origen, destino y temporales.

Las claves antiguas de desarrollo dejaron de funcionar. No hay secretos activos en appsettings.json ni .env.example. Docker exige POSTGRES_PASSWORD externo. El historial inicial contiene exclusivamente las antiguas credenciales de ejemplo; no deben reutilizarse.

Los archivos appsettings.Local.json solo se cargan en Development y se excluyen de publicación. Para desarrollo se generaron claves aleatorias locales. Son archivos locales de configuración, no un almacén cifrado; limitar acceso mediante ACL. En producción usar la provisión de secretos y rotación de la organización.

## Datos y auditoría

Se usa una migración EF versionada, no EnsureCreated. Puede crear una base nueva o adoptar el esquema original del MVP sin borrar datos. Detener API/Workers anteriores, respaldar la base y revisar el script SQL antes del despliegue. La migración inicial no admite Down automático para impedir que la adopción de datos termine en una eliminación accidental.

AuditEvents registra actor, método, ruta y estado de mutaciones exitosas en la misma transacción. El reaper registra expiraciones. GET /api/v1/audit devuelve las últimas 200 entradas. La API no permite alterar ni borrar auditoría; el administrador de PostgreSQL todavía puede hacerlo. Para retención regulatoria, enviar eventos a un sistema externo de auditoría.

El acceso a bases de indexación externas sigue requiriendo un usuario realmente de solo lectura. La comprobación de texto SQL es una ayuda, no una barrera de permisos de base de datos.
