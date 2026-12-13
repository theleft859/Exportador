# Tipo de PDF de salida

En Proyectos se selecciona PDF estándar (valor API `NONE`), PDF/A-1B, PDF/A-2B, PDF/A-2U o PDF/A-3B mediante el campo existente `pdfAProfile`. No requiere migración. La selección se conserva en el snapshot de cada exportación; editar el proyecto no cambia ejecuciones anteriores.

El Worker convierte los perfiles PDF/A con Ghostscript y exige veraPDF sobre el archivo final antes de publicarlo, incluso para snapshots antiguos que tenían la validación desactivada. PDF/A-2U requiere que las fuentes y caracteres Unicode sean procesables por el documento; la conformidad final la determina veraPDF. Requiere configurar Ghostscript, PdfADefinitionFile con ICC/OutputIntent y VeraPdf. La conversión o validación fallida impide publicar el resultado como conforme.

El Worker declara rutas configurables para OCRmyPDF, Poppler (`pdftotext`), Ghostscript, ExifTool, veraPDF, Tesseract, `PDFA_def.ps` y el perfil ICC sRGB. Al iniciar registra el estado de cada recurso; `Tools:FailOnMissing=true` convierte una instalación incompleta en error de arranque. En Linux/Docker se deben instalar veraPDF y el perfil PDF/A en las rutas indicadas o sobrescribirlas mediante variables `Tools__*`.

PDF/A-3b no incorpora adjuntos automáticamente. PDF estándar no fuerza una versión 1.7 o 2.0. Los perfiles A/U restantes, PDF/A-4, PDF/UA y PDF/X se muestran deshabilitados porque el motor actual no garantiza su generación.

## Firma y estampado mediante API externa

El Worker puede enviar opcionalmente el PDF ya convertido y validado a un proveedor externo configurando `ExternalPdfService:Enabled`, `Endpoint` y `ApiKey` en una fuente segura. `RequestMode=MULTIPART` envía `multipart/form-data` con el PDF en `FileField`; `RequestMode=BASE64` envía JSON con el documento codificado en Base64 bajo `Base64Field`. Ambos modos incluyen `recordKey` y `jobId`. El proveedor debe responder con el PDF final en el cuerpo HTTP. El archivo devuelto se publica y su hash se calcula nuevamente.

## Paquete documental configurable por proyecto

Cada proyecto puede definir `deliveryProfileJson`. La configuración se congela en el snapshot de cada exportación y controla los artefactos generados junto al PDF:

```json
{
  "emitManifest": true,
  "emitMetadataJson": true,
  "emitTextArtifacts": true,
  "emitQualityReport": true,
  "emitExceptions": true
  ,"emitMetadataXml": false,
  "requireCompleteExpedient": false,
  "requiredMetadata": []
}
```

El paquete genera el PDF, `*.metadata.json`, `*.json`, `*.md`, `*.quality.json`, `*.exceptions.json` y `*.manifest.json` en la misma carpeta. El manifiesto incluye la huella SHA-256 y el tamaño de cada archivo. La API publica el conjunto completo, no solo el PDF.

Si `emitMetadataXml` está activo también se genera `*.metadata.xml`. `requiredMetadata` permite exigir nombres de campos del JSON de indexación sin acoplar el exportador a un proyecto concreto; `requireCompleteExpedient` rechaza el job cuando el índice trae `isComplete=false`. Antes de publicar, la API recalcula todas las huellas del manifiesto y rechaza rutas inseguras, faltantes o alteradas.

La firma digital, el estampado de tiempo, el certificado de digitalización y sus evidencias son responsabilidad del proveedor externo.
