using System.Text.Json;
using System.Text.RegularExpressions;

namespace Skaphe.Exporter.Worker;

public static class TemplateRenderer
{
    private static readonly Regex Token = new("\\{([A-Za-z0-9_\\-.]+)\\}", RegexOptions.Compiled);

    public static Dictionary<string, string> ToVariables(LeaseResponse job)
    {
        var vars = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["BATCH_ID"] = job.BatchId,
            ["RECORD_KEY"] = job.RecordKey,
            ["PROJECT_CODE"] = job.Project.ProjectCode,
            ["EXPORT_ID"] = job.ExportId.ToString(),
            ["JOB_ID"] = job.JobId.ToString()
        };
        if (job.Metadata.ValueKind == JsonValueKind.Object)
        {
            foreach (var p in job.Metadata.EnumerateObject())
                vars[p.Name] = p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString() ?? "" : p.Value.ToString();
        }
        return vars;
    }

    public static string Render(string template, IReadOnlyDictionary<string, string> vars) =>
        Token.Replace(template ?? "", m => vars.TryGetValue(m.Groups[1].Value, out var v) ? v : "");

    public static string BuildOutputPath(LeaseResponse job, string? rootOverride = null)
    {
        var vars = ToVariables(job);
        var folderRaw = Render(job.Project.FolderTemplate, vars).Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
        var fileRaw = Render(job.Project.FileNameTemplate, vars);
        if (string.IsNullOrWhiteSpace(fileRaw)) fileRaw = job.RecordKey + ".pdf";
        if (!fileRaw.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) fileRaw += ".pdf";

        var segments = folderRaw.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries)
            .Select(SanitizeSegment)
            .Where(x => x.Length > 0)
            .ToArray();
        if (segments.Any(x => x is "." or "..")) throw new InvalidOperationException("La plantilla de carpeta contiene traversal no permitido.");
        var safeFile = SanitizeSegment(fileRaw);
        if (safeFile is "." or ".." || safeFile.Length == 0) throw new InvalidOperationException("Nombre de archivo inválido.");

        var path = string.IsNullOrWhiteSpace(rootOverride) ? job.Project.OutputRoot : Path.Combine(rootOverride, job.ExportId.ToString("N"), job.JobId.ToString("N"));
        foreach (var segment in segments) path = Path.Combine(path, segment);
        return Path.Combine(path, safeFile);
    }

    private static string SanitizeSegment(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var chars = value.Trim().Select(c => invalid.Contains(c) || c == ':' ? '_' : c).ToArray();
        var result = new string(chars).Trim().TrimEnd('.');
        return result.Length > 180 ? result[..180] : result;
    }
}
