# Tipo de PDF de salida

En Proyectos se selecciona PDF estándar (valor API `NONE`), PDF/A-1B, PDF/A-2B o PDF/A-3B mediante el campo existente `pdfAProfile`. No requiere migración. La selección se conserva en el snapshot de cada exportación; editar el proyecto no cambia ejecuciones anteriores.

El Worker convierte los perfiles PDF/A con Ghostscript y exige veraPDF sobre el archivo final antes de publicarlo, incluso para snapshots antiguos que tenían la validación desactivada. Requiere configurar Ghostscript, PdfADefinitionFile con ICC/OutputIntent y VeraPdf. La conversión o validación fallida impide publicar el resultado como conforme.

PDF/A-3b no incorpora adjuntos automáticamente. PDF estándar no fuerza una versión 1.7 o 2.0. Los perfiles A/U, PDF/A-4, PDF/UA y PDF/X se muestran deshabilitados porque el motor actual no garantiza su generación. El selector no implica soporte completo de esquemas XMP personalizados; esa ampliación requiere validación documental adicional.
