# Proyecto de exportación `vw_exportacion_armada2`

Esta guía configura un proyecto para consultar la vista PostgreSQL
`index.vw_exportacion_armada2` y publicar los PDF con esta estructura:

```text
\\192.168.11.50\Armada\Exportacion\observacion_lote\serie\subserie\tipo_documento.pdf
```

## 1. Consulta que debe guardarse en el proyecto

La API no consume directamente los nombres de columnas de la vista. Una
fuente externa debe devolver `record_key`, `page_start`, `page_end` y
`metadata_json`. Use esta consulta como `indexQuery`:

```sql
SELECT
    v.id::text AS record_key,
    v.pag_ini AS page_start,
    v.pag_fin AS page_end,
    jsonb_build_object(
        'OBSERVACION_LOTE', COALESCE(v.observacion_lote, ''),
        'SERIE', COALESCE(v.serie, ''),
        'SUBSERIE', COALESCE(v.subserie, ''),
        'TIPO_DOCUMENTO', COALESCE(v.tipo_documento, ''),
        'NOMBRE_EXPORTACION', COALESCE(v.nombre_exportacion, ''),
        'CAJA', COALESCE(v.caja::text, ''),
        'NRO_CARPETA', COALESCE(v.nro_carpeta::text, ''),
        'CARPETA', COALESCE(v.carpeta::text, ''),
        'RUTA_PROYECTO', COALESCE(v.ruta_proyecto, '')
    )::text AS metadata_json
FROM index.vw_exportacion_armada2 v
WHERE v.observacion_lote = @batchId
ORDER BY v.caja::integer, v.nro_carpeta, v.id, v.pag_ini;
```

En la orden de exportación, `batchId` debe ser exactamente el valor de
`observacion_lote`. Si el lote se identifica de otra forma, cambie únicamente
el `WHERE`.

## 2. Conexión de solo lectura

En la configuración del API agregue una clave que coincida con
`indexConnectionKey`. No guarde la contraseña en el frontend ni en la tabla
de proyectos:

```json
{
  "SourceConnections": {
    "ARMADA_INDEX": "Host=...;Port=5432;Database=...;Username=exporter_read;Password=...;SSL Mode=Require"
  }
}
```

El usuario debe tener permisos `CONNECT`, `USAGE` sobre el esquema `index` y
`SELECT` sobre la vista y sus objetos subyacentes.

## 3. Valores del proyecto

Use estos valores en `POST /api/v1/projects` o en la pantalla de proyectos:

```json
{
  "code": "ARMADA_EXPORTACION2",
  "name": "Armada - Exportación desde vw_exportacion_armada2",
  "active": true,
  "outputRoot": "/data/output",
  "folderTemplate": "{OBSERVACION_LOTE}/{SERIE}/{SUBSERIE}",
  "fileNameTemplate": "{TIPO_DOCUMENTO}.pdf",
  "indexSourceType": "PostgreSql",
  "indexConnectionKey": "ARMADA_INDEX",
  "indexQuery": "PEGAR_AQUI_LA_CONSULTA_DEL_PUNTO_1",
  "ocrMode": "DISABLED",
  "ocrLanguage": "spa",
  "autoRotate": true,
  "deskew": true,
  "clean": true,
  "compressionEnabled": false,
  "compressionProfile": "ebook",
  "pdfAProfile": "NONE",
  "requirePdfAValidation": false,
  "embedMetadata": false,
  "embedXmp": false,
  "metadataMapJson": "{}",
  "minCpuFreePercent": 50,
  "minRamFreePercent": 50,
  "maxWorkers": 30,
  "maxConcurrentJobsPerWorker": 1,
  "allowApiOverrides": true
}
```

`/data/output` es la ruta dentro del contenedor Linux. No se debe registrar
la ruta UNC directamente en `outputRoot`, porque el API la rechaza cuando se
ejecuta en Linux.

## 4. Montaje del destino SMB

Configure el recurso `\\192.168.11.50\Armada\Exportacion` como `/data/output`
en el servidor donde corre el Worker. Por ejemplo, en el entorno del Worker
Linux, el volumen debe equivaler a:

```text
\\192.168.11.50\Armada\Exportacion  ->  /data/output
```

El Worker debe poder crear carpetas y archivos en ese recurso. Si también se
usa un Worker Windows, configure el mismo destino como ruta accesible para
ese agente y su `PathMappings` correspondiente.

## 5. Crear la exportación

La orden todavía necesita un único PDF origen por exportación:

```json
{
  "projectId": "GUID_DEL_PROYECTO",
  "batchId": "VALOR_DE_observacion_lote",
  "sourcePdfPath": "/data/input/archivo-del-lote.pdf",
  "options": null
}
```

Luego consulte `GET /api/v1/exports/{id}` y `GET /api/v1/exports/{id}/jobs`.

## Importante sobre `ruta_proyecto`

La vista calcula una ruta distinta para cada registro, pero el contrato actual
de la API recibe `sourcePdfPath` una sola vez por exportación. Por eso
`RUTA_PROYECTO` se conserva como metadata, pero no se usa automáticamente como
origen. Esta configuración es válida si todos los registros del lote salen de
un mismo PDF origen. Si cada fila tiene un PDF origen diferente, hay que
extender el modelo para guardar `sourcePdfPath` por registro o crear una orden
por cada PDF; no conviene ignorar esa diferencia porque produciría rangos de
páginas tomados del archivo equivocado.

## Validaciones antes de ejecutar

1. Probar la consulta con el usuario de solo lectura y confirmar que devuelve
   las cuatro columnas requeridas.
2. Confirmar que `pag_ini` y `pag_fin` pertenecen al PDF origen indicado.
3. Confirmar que no existen dos filas con el mismo
   `observacion_lote/serie/subserie/tipo_documento`; de lo contrario dos jobs
   intentarán publicar el mismo nombre de archivo.
4. Verificar que el Worker tiene permisos de lectura del PDF origen y de
   escritura en `/data/output`.
