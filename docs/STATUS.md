# Estado verificado — 14 de septiembre de 2026

El proyecto es un MVP funcional en su flujo básico, todavía no preparado para producción. Se revisaron README, API, arquitectura, plan de proyecto, seguridad y plan de pruebas, y se contrastaron con API, Worker, frontend y scripts.

## Resultado de ejecución

- API y Worker: `dotnet build --no-restore` correcto tras corregir cuatro errores de compilación. Persisten siete advertencias NuGet de vulnerabilidades en SixLabors.ImageSharp 1.0.4, dependencia transitiva.
- Frontend: compilación de producción correcta con Angular 22.1 y Node 24.19.0 del runtime local. Node 22.22.0 instalado globalmente no satisface el mínimo de estos paquetes.
- PostgreSQL 18: instancia de demostración dentro de `.local/postgres`, escucha exclusivamente en 127.0.0.1:5434. Docker no está instalado; el compose original usa PostgreSQL 17 y no se probó.
- API en http://localhost:5080; consola en http://127.0.0.1:4200.
- Worker registrado con telemetría real. Inicialmente no recibió trabajos por tener aproximadamente 30 % de RAM libre frente al mínimo de 50 % del proyecto.
- Solo en el proyecto DEMO se bajó el mínimo de RAM a 20 %, manteniendo CPU mínima en 50 % y un trabajo simultáneo.
- Exportación `25709474-29ed-4930-a47f-d16650b4b677`, lote SAMPLE-001: tres trabajos completados sin errores.
- Se inspeccionaron los tres PDF de salida: dos páginas cada uno, título, asunto y expediente correctos; SHA-256 calculado independientemente coincide con la API.
- La consola muestra SAMPLE-001 como COMPLETED, progreso 3 / 3 y cero fallidos.

## Implementación y límites

| Área | Estado |
| --- | --- |
| Proyectos e indexación interna | Implementados; usados en la demo |
| Conectores PostgreSQL/SQL Server externos | Código presente; no probados con bases externas |
| Exportaciones, snapshot de registros y cola persistente | Funcionamiento básico verificado |
| Leasing y recursos | Asignación y bloqueo por RAM observados; competencia multiagente y recuperación no ensayadas |
| Split, nombres, metadata y SHA-256 | Verificados con tres documentos |
| OCR, compresión, XMP, PDF/A y veraPDF | Integraciones presentes; no ejecutadas ni certificadas |
| Dashboard, proyectos, exportaciones y agentes | Consola inicial disponible |
| Detalle de trabajos y reintento en pantalla | Incompleto: existe método retryJob pero no vista/botón que lo use |
| Seguridad empresarial y operación | OIDC, RBAC, secretos, observabilidad, HA y hardening pendientes |
| QA | Existe plan; no hay suite automatizada ni proyectos de pruebas |

## Hallazgos prioritarios pendientes

1. Actualizar/reemplazar la cadena PDF que incorpora ImageSharp vulnerable y ejecutar regresión documental.
2. Corregir reintento manual: el endpoint vuelve a PENDING sin reiniciar Attempts; al alcanzar MaxAttempts el scheduler no vuelve a asignarlo. También admite estados distintos de FAILED.
3. Actualizar estado agregado al arrendar: LeaseService no llama a RefreshAsync, por lo que una exportación puede permanecer QUEUED durante el primer trabajo. RefreshAsync tampoco limpia CompletedAtUtc al reabrir una exportación.
4. Hacer transaccionales las transiciones y límites: reaper, renew y complete pueden competir; los topes por agente/proyecto se consultan antes de asignar y pueden excederse con solicitudes simultáneas.
5. Reforzar idempotencia: se regenera el PDF antes de comparar hashes con el destino; fechas/identificadores del PDF pueden cambiar y provocar conflicto tras una caída antes de confirmar complete.
6. Validar veraPDF de forma estructurada: buscar la subcadena COMPLIANT puede aceptar NON-COMPLIANT. No asumir conformidad archivística con esta comprobación.
7. Congelar también las opciones del proyecto al crear la exportación. Hoy se fotografía la indexación, pero el lease toma la configuración vigente del proyecto.
8. Completar validación de entradas, autenticación corporativa, restricción CORS, gestión de secretos, migraciones EF y auditoría. Actualmente se usa EnsureCreated y claves de desarrollo.
9. Completar consola de errores/reintentos, actualización periódica y navegación móvil: el CSS oculta el texto de botones por debajo de 1050 px sin proporcionar iconos separados.

Estos hallazgos son revisión estática salvo donde se indica una prueba concreta. No se realizaron pruebas de carga, apagado de agentes, NAS intermitente, dos Workers concurrentes ni herramientas externas.

## Cambios realizados para ejecutar

- Referencia Microsoft.Extensions.Http agregada al Worker.
- Asignaciones a Producer de solo lectura sustituidas por escritura en el diccionario PDF.
- Puerto de launchSettings alineado con README/Worker/frontend: 5080.
- Dependencias Angular 22.2 inexistentes sustituidas por framework 22.1.6 y herramientas 22.1.8; TypeScript 6.0 y package-lock generado.
- Eliminadas opciones TypeScript obsoletas baseUrl y downlevelIteration.
- Notificación explícita a detección de cambios al finalizar operaciones asíncronas para actualizar la interfaz sin otro clic.
- .gitignore ampliado para .local, .angular y .vs; base de datos y resultados quedan fuera de Git.

## Arranque posterior

Desde la raíz, con .NET 10 y una versión Node compatible en PATH:

```powershell
# Instancia local ya inicializada durante esta revisión:
& 'C:/Program Files/PostgreSQL/18/bin/pg_ctl.exe' -D "$PWD/.local/postgres" -l "$PWD/.local/postgres.log" -o '-p 5434 -h 127.0.0.1' start

# Terminal 1:
dotnet run --project src/Skaphe.Exporter.Api

# Terminal 2:
dotnet run --project src/Skaphe.Exporter.Worker -- --Agent:DataDirectory="$PWD/.local/worker"

# Terminal 3:
cd src/Skaphe.Exporter.Web
npm ci
npm start
```

Alternativamente, en una instalación con Docker, `docker compose up -d postgres` ocupa el mismo puerto; no iniciar ambas bases simultáneamente.

La configuración de desarrollo ya contiene las claves de demostración. En la consola: API http://localhost:5080 y clave change-me-api-key. Los procesos iniciados en esta revisión son de desarrollo, no servicios Windows instalados.

Para otra demo, `scripts/demo-seed.ps1 -SamplePdfPath <ruta absoluta PDF> -OutputRoot <carpeta nueva>` crea/reutiliza DEMO e inserta SAMPLE-001. Usar una salida nueva evita conflictos con documentos ya generados. En equipos que exigen firma, ejecutar el script según la política aprobada de la organización.

Para detener: Ctrl+C en los procesos de API, Worker y frontend; para la base local:

```powershell
& 'C:/Program Files/PostgreSQL/18/bin/pg_ctl.exe' -D "$PWD/.local/postgres" stop -m fast
```

## Repositorio

Git local inicializado en la raíz, rama main. No se ha creado ni publicado un remoto: no se indicó proveedor, cuenta u organización de destino.
