# Envío desde IndexAI

POST /api/v1/exports acepta projectId, batchId, sourcePdfPath, options (opcional) y divisions. Cada división lleva recordKey, pageStart, pageEnd y metadata. Con divisions presente, los registros se fotografían directamente en la exportación, sin consultar ni modificar la indexación. La transacción existente incluye exportación, documentos, trabajos y auditoría.

Si Incrustar metadata está activo según las opciones efectivas, cada división requiere metadata.pdfMetadata.native y metadata.pdfMetadata.additional. Las propiedades nativas son title, author, subject, keywords, creator y producer. Los valores son textos, salvo keywords que también admite un arreglo de textos. Las propiedades adicionales contienen textos.

Devuelve 202 con id y Location: /api/v1/exports/{id}. Consultar GET /api/v1/exports/{id} y GET /api/v1/exports/{id}/jobs. Sin divisions conserva la consulta de indexación anterior. Un arreglo vacío es inválido; recordKey debe ser único sin distinguir mayúsculas. El conteo físico de páginas y acceso al archivo se comprueban en el Worker. No se carga el binario del PDF: se envía una ruta accesible al agente.

En desarrollo usar X-API-Key. Desde otro equipo sustituir localhost por la dirección accesible de la API y configurar escucha, red y CORS si se invoca desde navegador. Repetir POST crea otra exportación: no reenviar automáticamente ante una respuesta incierta sin comprobar el historial.
