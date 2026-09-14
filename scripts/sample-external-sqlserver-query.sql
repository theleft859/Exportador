-- Ejemplo de IndexQuery para un proyecto SQL Server.
-- Debe ejecutarse con un usuario de SOLO LECTURA.
SELECT
    CAST(id AS nvarchar(100)) AS record_key,
    pagina_inicial AS page_start,
    pagina_final AS page_end,
    (
        SELECT expediente AS EXPEDIENTE,
               tipo_documental AS TIPO_DOCUMENTAL,
               radicado AS RADICADO,
               fecha_documento AS FECHA_DOCUMENTO
        FOR JSON PATH, WITHOUT_ARRAY_WRAPPER
    ) AS metadata_json
FROM documentos_indexados
WHERE lote_id = @batchId
ORDER BY pagina_inicial;
