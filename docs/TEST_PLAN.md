# Plan de pruebas

## Funcionales

- split de una página.
- split de múltiples páginas.
- rango fuera del PDF.
- metadata faltante.
- caracteres inválidos en nombres.
- carpetas anidadas.
- OCR disabled/auto/always.
- PDF/A off/1b/2b/3b.
- XMP on/off.
- compresión on/off.
- SHA-256.

## Scheduler

- Worker CPU libre 49% => sin job para proyecto con mínimo 50%.
- Worker RAM libre 49% => sin job.
- Worker 70/70 => obtiene job.
- dos Workers compiten por mismo job => solo uno obtiene lease.
- lease vence => job vuelve a pending.
- máximo de intentos => failed.
- agente deshabilitado => no recibe trabajo.

## Fallos

- PDF no existe.
- PDF corrupto.
- NAS inaccesible.
- OCRmyPDF no instalado.
- Ghostscript falla.
- veraPDF falla.
- API cae después del procesamiento y antes de complete.
- Worker apagado durante job.

## Carga

Objetivo inicial recomendado:

- 100.000 registros por exportación.
- 50 Workers.
- jobs de 1–20 páginas.
- medición de throughput y carga de PostgreSQL.

## Regresión ejecutable incorporada

```powershell
dotnet restore
dotnet test --no-restore
# Con PostgreSQL local en 5434 y appsettings.Local.json configurado:
./scripts/test-integration.ps1 -Python python
```

La integración requiere psql (parámetro Psql) y Python 3 sin librerías externas. Crea una base nueva con prefijo skaphe_regression_, arranca la API en 5081 y la detiene al terminar. Conserva la base para diagnóstico. No debe haber otro proceso en 5081. Usa credenciales de desarrollo locales; no apuntar a producción.

Cobertura añadida: split de 1/2 páginas y tres rangos del ejemplo, metadata, SHA-256, rangos inválidos, reintento desde otro Worker, recuperación antes de publicar, alteración del destino, parser veraPDF fail-closed y permisos de grupos. La prueba HTTP cubre límites de recursos y concurrencia, snapshot, agotamiento/reinicio de intentos, estados agregados, tokens incorrectos, complete repetido, reaper, CORS, validación y auditoría.

Quedan como pruebas de infraestructura: Kerberos/NTLM real y grupos AD, NAS/SMB, herramientas OCR/PDF-A instaladas, rendimiento y varias instancias físicas del servidor.
