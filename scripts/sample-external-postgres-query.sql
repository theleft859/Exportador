-- Ejemplo de IndexQuery para un proyecto PostgreSQL.
-- Debe ejecutarse con un usuario de SOLO LECTURA.
SELECT
    id::text AS record_key,
    pagina_inicial AS page_start,
    pagina_final AS page_end,
    jsonb_build_object(
        'EXPEDIENTE', expediente,
        'TIPO_DOCUMENTAL', tipo_documental,
        'RADICADO', radicado,
        'FECHA_DOCUMENTO', fecha_documento
    )::text AS metadata_json
FROM documentos_indexados
WHERE lote_id = @batchId
ORDER BY pagina_inicial;
