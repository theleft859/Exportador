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
