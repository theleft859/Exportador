# Estado tras las nueve correcciones

Fecha: 14 de septiembre de 2026. Este informe sustituye el diagnóstico inicial, conservado en el historial Git.

## Cambios y evidencia

| Punto | Corrección | Verificación |
| --- | --- | --- |
| 1. Cadena PDF | PDFsharp 6.2.4 reemplaza PdfSharpCore; ImageSharp ya no es dependencia | Auditoría NuGet transitiva sin vulnerabilidades conocidas; split, metadata y hashes probados |
| 2. Reintento | Solo FAILED; reinicia Attempts, token y fechas del intento | Agotamiento de 3 intentos, reencolado y rechazo de PENDING/LEASED/COMPLETED |
| 3. Estado agregado | Actualizado dentro de la transacción del lease; limpia CompletedAtUtc al reabrir | PROCESSING durante el primer trabajo; reapertura de COMPLETED_WITH_ERRORS |
| 4. Concurrencia | Transacción PostgreSQL y advisory lock compartido; token por asignación; vencimientos comprobados | 16 solicitudes simultáneas, una asignación; 8 confirmaciones repetidas; tokens antiguos rechazados; recuperación por reaper |
| 5. Idempotencia | Recibo durable con huella de entrada/opciones y hash; archivo preparado y publicación por rename | Reintento desde otro directorio de Worker conserva bytes; recuperación entre recibo y publicación; rechazo de cambios y corrupción |
| 6. veraPDF | XML estructurado, conformidad explícita y contadores de errores; perfil solicitado explícito | Casos positivos, negativos, incompletos, texto NON-COMPLIANT y DTD malicioso |
| 7. Configuración congelada | ProjectSnapshotJson al crear la exportación, usado para opciones y límites | Editar OCR y RAM del proyecto no altera la exportación existente |
| 8. Seguridad y datos | Windows Negotiate, RBAC por grupos, CORS explícito, claves por agente, secretos fuera de Git, validación y migración EF, auditoría transaccional | Pruebas de roles, validación, CORS, credenciales, auditoría; migración de base existente y nueva |
| 9. Consola | Detalle de trabajos, errores, reintento de FAILED, refresco cada 10 s y navegación móvil legible | Compilación Angular, revisión de detalle real y viewport de 390 px |

## Resultados

- Build .NET: cero errores y advertencias.
- 23 casos automatizados .NET pasan (15 documentales + 8 de autorización).
- Regresión HTTP/PostgreSQL completa pasa en una base aislada nueva mediante scripts/test-integration.ps1.
- EF no encuentra diferencias entre el modelo y la migración.
- Angular compila. La consola local carga datos mediante proxy de desarrollo sin exponer la clave al navegador.
- CORRECCIONES-001: exportación 4f457d0b-1a87-418c-803d-a3e0279a7045, 3/3 completados, resultados en samples/output/hardened.

## Límites de la verificación

- Los permisos de los grupos se probaron con identidades de prueba. La negociación real Kerberos/NTLM, pertenencia de usuarios y políticas del navegador deben comprobarse en el servidor de dominio; no se crearon grupos ni se modificó Active Directory.
- OCR, Ghostscript, ExifTool y el ejecutable real veraPDF no forman parte de esta prueba. El parser se verificó con informes estructurados; esto no certifica PDF/A de los resultados de la demo, que usa PDF/A deshabilitado.
- El bloqueo PostgreSQL serializa todas las mutaciones, incluso entre instancias de API. Prioriza consistencia; no se ha medido su throughput a gran escala.
- La auditoría persiste actor, método, recurso y resultado de mutaciones exitosas, junto con expiraciones de lease. No contiene cuerpos, claves ni SQL. No equivale a un archivo externo inmutable ni guarda diferencias de campos o todos los intentos denegados.
- Los recibos y archivos .ready/.lock requieren ACL de la carpeta de salida. La recuperación se comprobó en disco local; validar comportamiento del NAS/SMB real antes de producción.
- Exportaciones anteriores a esta versión reciben una copia de la configuración vigente durante la migración: no es posible reconstruir opciones históricas que el MVP no guardó.

## Acceso y operación

Consola: http://127.0.0.1:4200. API: http://localhost:5080. La demo utiliza modo Development explícito y secretos en archivos appsettings.Local.json ignorados por Git, que no se publican. Producción usa Windows y no carga esos archivos.

Consulte SECURITY.md para los grupos y configuración de dominio, y TEST_PLAN.md para repetir las pruebas. No publique el servidor Angular de desarrollo. Para servir la consola corporativa desde la API, copie el contenido del directorio browser del build Angular al wwwroot de la API publicada; así ambas comparten origen.

## Arranque después de las correcciones

Requiere PostgreSQL en ejecución, .NET 10 y Node compatible (se verificó Node 24.19). En este equipo la configuración local ya existe. Para una instalación nueva, ejecutar scripts/configure-development.ps1 con ConnectionString proporcionada desde una fuente segura; genera las claves y no sobrescribe configuración existente.

```powershell
# Terminal API (launchSettings usa Development):
dotnet run --project src/Skaphe.Exporter.Api

# Terminal Worker:
$env:DOTNET_ENVIRONMENT='Development'
dotnet run --project src/Skaphe.Exporter.Worker

# Terminal consola:
cd src/Skaphe.Exporter.Web
npm ci
npm start
```

La consola usa el proxy local; no necesita introducir la clave. El proxy se limita al modo Development y el servidor Angular a 127.0.0.1. En producción no se usa este proxy: publicar el build de Angular en wwwroot de la API o configurar la URL corporativa y su CORS.

La base de demostración inicial se conserva en .local/postgres. Si está detenida:

```powershell
& 'C:/Program Files/PostgreSQL/18/bin/pg_ctl.exe' -D "$PWD/.local/postgres" -l "$PWD/.local/postgres.log" -o '-p 5434 -h 127.0.0.1' start
```

Para revisar/aplicar migraciones use dotnet-ef 10.0.12. En este equipo está en .local/tools; el script SQL se genera con migrations script --idempotent. En producción no habilitar migración automática con la cuenta habitual del servicio.

Prueba manual adicional: REINTENTO-UI falló por PDF ausente y agotó tres intentos. Se restauró el PDF, se pulsó Reintentar en la consola y terminó COMPLETED 1/1 con Attempts=1. El refresco periódico mostró el resultado sin otra acción. Los cinco botones de navegación se verificaron legibles en 390 px.

Comprobación de dominio real: se inició una instancia temporal en modo Windows. El cliente PowerShell rechazó autenticar por HTTP local; no se deshabilitó esa protección. La instancia temporal se cerró. Verificar Kerberos/NTLM con el origen corporativo HTTPS.
