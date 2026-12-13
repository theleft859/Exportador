using System.Security.Cryptography;
using System.Text.Json;
using System.Xml.Linq;

namespace Skaphe.Exporter.Worker;

public sealed class PackageBuilder(IConfiguration cfg, ProcessRunner runner, ILogger<PackageBuilder> log)
{
    public async Task<IReadOnlyList<string>> BuildAsync(string pdfPath, string destinationPdf, LeaseResponse job, string work, string sha256, CancellationToken ct)
    {
        var options = DeliveryProfile.Parse(job.Project.DeliveryProfileJson);
        Validate(job, destinationPdf, options);
        var files = new List<string>();
        var stem = Path.GetFileNameWithoutExtension(destinationPdf);
        var metadata = JsonSerializer.Serialize(new
        {
            schema = "skaphe.delivery.metadata.v1",
            expediente = job.RecordKey,
            expedientePadre = job.RecordKey,
            lote = job.BatchId,
            exportId = job.ExportId,
            objeto = new { id = job.JobId, nombre = Path.GetFileName(destinationPdf), formato = "application/pdf", secuencia = job.PageStart, paginas = job.PageEnd - job.PageStart + 1, sha256 },
            metadata = job.Metadata
        }, new JsonSerializerOptions { WriteIndented = true });
        if (options.EmitMetadataJson) files.Add(await WriteAsync(Path.Combine(work, stem + ".metadata.json"), metadata, ct));
        if (options.EmitMetadataXml)
        {
            var xml = new XDocument(new XElement("deliveryMetadata",
                new XAttribute("schema", "skaphe.delivery.metadata.v1"),
                new XElement("expediente", job.RecordKey), new XElement("lote", job.BatchId),
                new XElement("exportId", job.ExportId), new XElement("file", new XAttribute("name", Path.GetFileName(destinationPdf)),
                    new XAttribute("sha256", sha256), new XAttribute("pages", job.PageEnd - job.PageStart + 1))));
            files.Add(await WriteAsync(Path.Combine(work, stem + ".metadata.xml"), xml.ToString(), ct));
        }
        if (options.EmitTextArtifacts)
        {
            var textPath = Path.Combine(work, stem + ".txt");
            var textResult = await runner.RunAsync(cfg["Tools:PdfToText"] ?? "pdftotext.exe", new[] { "-layout", pdfPath, textPath }, ct);
            var content = textResult.ExitCode == 0 && File.Exists(textPath) ? await File.ReadAllTextAsync(textPath, ct) : "";
            files.Add(await WriteAsync(Path.Combine(work, stem + ".json"), JsonSerializer.Serialize(new { expediente = job.RecordKey, contenido = content, origen = Path.GetFileName(pdfPath) }, new JsonSerializerOptions { WriteIndented = true }), ct));
            files.Add(await WriteAsync(Path.Combine(work, stem + ".md"), $"# {job.RecordKey}\n\nLote: {job.BatchId}\nPáginas: {job.PageStart}-{job.PageEnd}\n\n{content}\n", ct));
            try { File.Delete(textPath); } catch { }
        }
        if (options.EmitQualityReport)
            files.Add(await WriteAsync(Path.Combine(work, stem + ".quality.json"), JsonSerializer.Serialize(new { status = "READY_FOR_EXTERNAL_SIGNATURE", pdfAProfile = job.Project.PdfAProfile, sha256, pages = job.PageEnd - job.PageStart + 1, signature = "DELEGATED_TO_EXTERNAL_API", validation = "LOCAL_PACKAGE_VALIDATION_PASSED" }, new JsonSerializerOptions { WriteIndented = true }), ct));
        if (options.EmitExceptions)
        {
            var exceptions = job.Metadata.ValueKind == JsonValueKind.Object && job.Metadata.TryGetProperty("exceptions", out var value) ? value : JsonSerializer.SerializeToElement(Array.Empty<object>());
            files.Add(await WriteAsync(Path.Combine(work, stem + ".exceptions.json"), JsonSerializer.Serialize(exceptions, new JsonSerializerOptions { WriteIndented = true }), ct));
        }
        if (options.EmitManifest)
        {
            var entries = new List<object> { new { path = Path.GetFileName(destinationPdf), sha256, bytes = new FileInfo(pdfPath).Length, mediaType = "application/pdf" } };
            foreach (var file in files) entries.Add(new { path = Path.GetFileName(file), sha256 = await HashAsync(file, ct), bytes = new FileInfo(file).Length, mediaType = "application/json" });
            files.Add(await WriteAsync(Path.Combine(work, stem + ".manifest.json"), JsonSerializer.Serialize(new { schema = "skaphe.delivery.manifest.v1", generatedAtUtc = DateTime.UtcNow, expediente = job.RecordKey, exportId = job.ExportId, files = entries }, new JsonSerializerOptions { WriteIndented = true }), ct));
        }
        log.LogInformation("Paquete documental generado para {JobId}: {Count} artefactos", job.JobId, files.Count);
        return files;
    }

    private static async Task<string> WriteAsync(string path, string content, CancellationToken ct) { await File.WriteAllTextAsync(path, content, ct); return path; }
    private static async Task<string> HashAsync(string path, CancellationToken ct) { await using var stream = File.OpenRead(path); return Convert.ToHexString(await SHA256.HashDataAsync(stream, ct)); }

    private static void Validate(LeaseResponse job, string destinationPdf, DeliveryProfile options)
    {
        if (string.IsNullOrWhiteSpace(job.RecordKey) || string.IsNullOrWhiteSpace(job.BatchId)) throw new InvalidOperationException("El paquete requiere expediente y lote.");
        var name = Path.GetFileName(destinationPdf);
        if (name.Length > options.MaxFileNameLength || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) throw new InvalidOperationException("El nombre del documento no cumple la política del proyecto.");
        if (job.PageStart < 1 || job.PageEnd < job.PageStart) throw new InvalidOperationException("La secuencia de páginas del expediente es inválida.");
        foreach (var field in options.RequiredMetadata ?? Array.Empty<string>())
            if (job.Metadata.ValueKind != JsonValueKind.Object || !job.Metadata.TryGetProperty(field, out var value) || value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined || (value.ValueKind == JsonValueKind.String && string.IsNullOrWhiteSpace(value.GetString())))
                throw new InvalidOperationException($"Falta el campo obligatorio de metadata: {field}.");
        if (options.RequireCompleteExpedient && job.Metadata.ValueKind == JsonValueKind.Object && job.Metadata.TryGetProperty("isComplete", out var complete) && complete.ValueKind == JsonValueKind.False)
            throw new InvalidOperationException("El expediente está marcado como incompleto.");
    }
}

public sealed record DeliveryProfile(bool EmitManifest, bool EmitMetadataJson, bool EmitTextArtifacts, bool EmitQualityReport, bool EmitExceptions, bool EmitMetadataXml = false, int MaxFileNameLength = 180, bool RequireCompleteExpedient = false, string[]? RequiredMetadata = null, bool ReplaceOriginal = false)
{
    public static DeliveryProfile Parse(string json)
    {
        try
        {
            var parsed = JsonSerializer.Deserialize<DeliveryProfile>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            if (parsed is null) return Default;
            return parsed with { RequiredMetadata = parsed.RequiredMetadata ?? Array.Empty<string>(), MaxFileNameLength = parsed.MaxFileNameLength <= 0 ? 180 : parsed.MaxFileNameLength };
        }
        catch { return Default; }
    }
    public static DeliveryProfile Default => new(true, true, true, true, true, false, 180, false, Array.Empty<string>());
}
