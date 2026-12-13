using System.Text.Json;
using System.Text.RegularExpressions;
using Skaphe.Exporter.Api.Contracts;

namespace Skaphe.Exporter.Api.Services;

public sealed class InputValidation : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        foreach (var arg in context.Arguments)
        {
            var error = Validate(arg);
            if (error is not null) return Results.BadRequest(new { error = "VALIDATION_ERROR", message = error });
            var cfg = context.HttpContext.RequestServices.GetRequiredService<IConfiguration>();
            var path = arg switch { ProjectUpsertRequest p => p.OutputRoot, CreateExportRequest e => e.SourcePdfPath, _ => null };
            if (path is not null && arg is not CreateExportRequest)
            {
                var roots = cfg.GetSection(arg is ProjectUpsertRequest ? "Security:AllowedOutputRoots" : "Security:AllowedSourceRoots").Get<string[]>() ?? [];
                var normalized = MapPath(path, cfg);
                if ((roots.Length > 0 || cfg["Security:Mode"] != "Development") && !roots.Any(root => WithinRoot(normalized, root)))
                    return Results.BadRequest(new { error = "PATH_NOT_ALLOWED" });
            }
            var agent = arg switch {
                WorkerRegisterRequest r => r.AgentId, WorkerHeartbeatRequest r => r.AgentId,
                WorkerLeaseRequest r => r.AgentId, RenewJobRequest r => r.AgentId,
                CompleteJobRequest r => r.AgentId, FailJobRequest r => r.AgentId, _ => null };
            var identity = context.HttpContext.Items["WorkerIdentity"] as string;
            if (agent is not null && identity is not ("development-worker" or "shared-worker") && identity != agent)
                return Results.Forbid();
        }
        return await next(context);
    }

    private static bool WithinRoot(string path, string root)
    {
        var full = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar);
        var parent = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar);
        return full.Equals(parent, StringComparison.OrdinalIgnoreCase) || full.StartsWith(parent + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    public static string? Validate(object? value)
    {
        bool Text(string? s, int max = 256) => !string.IsNullOrWhiteSpace(s) && s.Length <= max && !s.Contains('\0');
        bool PathOk(string? s) => Text(s, 2048) && (Path.IsPathFullyQualified(s!) || s!.StartsWith(@"\\", StringComparison.Ordinal));
        bool Percent(double n) => double.IsFinite(n) && n >= 0 && n <= 100;
        bool Choice(string? s, params string[] choices) => choices.Contains(s, StringComparer.OrdinalIgnoreCase);
        bool JsonObject(string? json) { try { using var d = JsonDocument.Parse(json ?? ""); return d.RootElement.ValueKind == JsonValueKind.Object; } catch { return false; } }
        switch (value)
        {
            case ProjectUpsertRequest p:
                if (p.IndexConnectionKey is null || p.IndexQuery is null) return "Clave de conexión y consulta deben ser cadenas.";
                if (p.OutputRoot?.StartsWith(@"\\", StringComparison.Ordinal) == true)
                    return "La ruta UNC de Windows no está disponible dentro del contenedor Linux. Monte el recurso SMB en el servidor y use /data/output.";
                if (!Text(p.Code, 64) || !Text(p.Name) || !PathOk(p.OutputRoot) || !Text(p.FileNameTemplate) || p.FolderTemplate is null || p.FolderTemplate.Length > 1024) return "Código, nombre, ruta absoluta y plantillas válidas son obligatorios.";
                if (!Choice(p.OcrMode, "DISABLED", "AUTO", "ALWAYS") || !Choice(p.PdfAProfile, "NONE", "PDF/A-1B", "PDF/A-2B", "PDF/A-3B") || !Choice(p.CompressionProfile, "screen", "ebook", "printer", "prepress")) return "Perfil documental inválido.";
                if (!Regex.IsMatch(p.OcrLanguage ?? "", "^[a-zA-Z_]+(\\+[a-zA-Z_]+)*$")) return "Idioma OCR inválido.";
                if (p.RequirePdfAValidation && Choice(p.PdfAProfile, "NONE")) return "Validar PDF/A requiere un perfil PDF/A.";
                if (!Choice(p.IndexSourceType, "Internal", "PostgreSql", "SqlServer")) return "Fuente de indexación inválida.";
                if (!Choice(p.IndexSourceType, "Internal") && (!Text(p.IndexConnectionKey) || !Text(p.IndexQuery, 20000))) return "Conexión y consulta requeridas.";
                if (p.MetadataMapJson?.Length > 16000 || !JsonObject(p.MetadataMapJson)) return "Mapeo de metadata debe ser un objeto JSON.";
                if (p.IndexProfileJson?.Length > 16000 || !JsonObject(p.IndexProfileJson)) return "Perfil de indexación debe ser un objeto JSON.";
                try { if (JsonSerializer.Deserialize<Dictionary<string,string>>(p.MetadataMapJson!)!.Any(x => !Text(x.Key) || !Text(x.Value))) return "Mapeo de metadata inválido."; } catch { return "Mapeo de metadata debe contener valores de texto."; }
                if (!Percent(p.MinCpuFreePercent) || !Percent(p.MinRamFreePercent) || p.MaxWorkers is < 1 or > 10000 || p.MaxConcurrentJobsPerWorker is < 1 or > 64) return "Límites de recursos inválidos.";
                break;
            case IndexRecordRequest r:
                if (r.ProjectId == Guid.Empty || !Text(r.BatchId) || !Text(r.RecordKey) || r.PageStart < 1 || r.PageEnd < r.PageStart || r.Metadata.ValueKind != JsonValueKind.Object || r.Metadata.GetRawText().Length > 64000) return "Registro o rango de páginas inválido.";
                break;
            case CreateExportRequest r:
                if (r.Divisions is not null)
                {
                    if (r.Divisions.Count is < 1 or > 10000) return "divisions debe contener entre 1 y 10000 documentos.";
                    if (r.Divisions.Any(d => d is null || !Text(d.RecordKey) || d.PageStart < 1 || d.PageEnd < d.PageStart || d.Metadata.ValueKind != JsonValueKind.Object || d.Metadata.GetRawText().Length > 64000)) return "División inválida: revisa recordKey, páginas y metadata.";
                    if (r.Divisions.Select(d => d.RecordKey).Distinct(StringComparer.OrdinalIgnoreCase).Count() != r.Divisions.Count) return "recordKey debe ser único dentro de divisions.";
                }
                if (r.ProjectId == Guid.Empty || !Text(r.BatchId) || !PathOk(r.SourcePdfPath)) return "Proyecto, lote y PDF con ruta absoluta requeridos.";
                if (r.IndexPayload is { } payload && (payload.ValueKind != JsonValueKind.Object || !payload.TryGetProperty("documents", out var docs) || docs.ValueKind != JsonValueKind.Array || docs.GetArrayLength() == 0)) return "indexPayload debe contener documents[].";
                if (r.Options?.OcrMode is { } ocr && !Choice(ocr, "DISABLED", "AUTO", "ALWAYS")) return "OCR inválido.";
                if (r.Options?.PdfAProfile is { } pdfa && !Choice(pdfa, "NONE", "PDF/A-1B", "PDF/A-2B", "PDF/A-3B")) return "PDF/A inválido.";
                break;
            case DirectOcrRequest r:
                if (r.ProjectId == Guid.Empty || r.PdfPaths is null || r.PdfPaths.Count is < 1 or > 100000 || r.PdfPaths.Any(p => !PathOk(p)) || (!r.ReplaceOriginal && !PathOk(r.OutputRoot)) || !Regex.IsMatch(r.OcrLanguage ?? "", "^[a-zA-Z_]+(\\+[a-zA-Z_]+)*$") || r.MaxWorkers is < 1 or > 10000 || r.MaxConcurrentJobsPerWorker is < 1 or > 64) return "Configuración OCR directa inválida.";
                break;
            case WorkerRegisterRequest r when !Text(r.AgentId) || !Text(r.Hostname) || !Text(r.Version) || !Choice(r.Platform, "Linux", "Windows"): return "Agente inválido.";
            case WorkerHeartbeatRequest r when !Text(r.AgentId) || !Text(r.Hostname) || !Text(r.Version) || !Percent(r.CpuFreePercent) || !Percent(r.RamFreePercent) || r.CurrentJobs < 0 || !Choice(r.Status, "AVAILABLE", "BUSY", "RESOURCE_PRESSURE", "ERROR") || !Choice(r.Platform, "Linux", "Windows") || r.LastError?.Length > 4000: return "Telemetría inválida.";
            case WorkerLeaseRequest r when !Text(r.AgentId) || !Percent(r.CpuFreePercent) || !Percent(r.RamFreePercent) || !Choice(r.Platform, "Linux", "Windows"): return "Recursos inválidos.";
            case RenewJobRequest r when !Text(r.AgentId) || r.LeaseToken == Guid.Empty: return "Lease inválido.";
            case CompleteJobRequest r when !Text(r.AgentId) || r.LeaseToken == Guid.Empty || !PathOk(r.OutputPath) || r.OutputBytes <= 0 || !Regex.IsMatch(r.Sha256 ?? "", "^[A-Fa-f0-9]{64}$"): return "Resultado inválido.";
            case FailJobRequest r when !Text(r.AgentId) || r.LeaseToken == Guid.Empty || !Text(r.Error, 64000): return "Fallo inválido.";
        }
        return null;
    }

    private static string MapPath(string path, IConfiguration cfg)
    {
        foreach (var section in cfg.GetSection("PathMappings").GetChildren().OrderByDescending(x => x["From"]?.Length ?? 0))
        {
            var from = section["From"]; var to = section["To"];
            if (!string.IsNullOrWhiteSpace(from) && !string.IsNullOrWhiteSpace(to) && path.StartsWith(from, StringComparison.OrdinalIgnoreCase))
                return Path.Combine(to, path[from.Length..].TrimStart('/', '\\').Replace('\\', Path.DirectorySeparatorChar));
        }
        return path;
    }

    public static string? ValidatePdfMetadata(JsonElement metadata)
    {
        if (metadata.ValueKind != JsonValueKind.Object || !metadata.TryGetProperty("pdfMetadata", out var pdf) || pdf.ValueKind != JsonValueKind.Object || !pdf.TryGetProperty("native", out var native) || native.ValueKind != JsonValueKind.Object || !pdf.TryGetProperty("additional", out var additional) || additional.ValueKind != JsonValueKind.Object)
            return "PDF_METADATA_REQUIRED: incluye metadata.pdfMetadata.native y additional.";
        foreach (var p in native.EnumerateObject())
        {
            if (p.Name is not ("title" or "author" or "subject" or "keywords" or "creator" or "producer")) return $"Propiedad nativa no soportada: {p.Name}";
            if (p.Name == "keywords" && p.Value.ValueKind == JsonValueKind.Array)
            { if (p.Value.EnumerateArray().Any(v => v.ValueKind != JsonValueKind.String)) return "keywords debe contener textos."; }
            else if (p.Value.ValueKind != JsonValueKind.String) return $"{p.Name} debe ser texto.";
        }
        if (additional.EnumerateObject().Any(p => p.Value.ValueKind != JsonValueKind.String)) return "Las propiedades adicionales deben contener texto.";
        return null;
    }
}
