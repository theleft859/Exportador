using System.Globalization;
using System.Text;

namespace Skaphe.Exporter.Worker;

public sealed class OcrIndexer(MeilisearchClient search, ProcessRunner runner, IConfiguration cfg, ILogger<OcrIndexer> log)
{
    public async Task IndexAsync(LeaseResponse job, string pdfPath, CancellationToken ct)
    {
        if (!search.Enabled) return;
        var tool = cfg["Tools:PdfToText"] ?? "pdftotext";
        var documents = new List<OcrPageDocument>();
        var pageCount = job.PageEnd - job.PageStart + 1;
        for (var localPage = 1; localPage <= pageCount; localPage++)
        {
            var result = await runner.RunAsync(tool, new[] { "-f", localPage.ToString(CultureInfo.InvariantCulture), "-l", localPage.ToString(CultureInfo.InvariantCulture), "-layout", "-enc", "UTF-8", pdfPath, "-" }, ct);
            if (result.ExitCode != 0) throw new InvalidOperationException($"No fue posible extraer OCR de {pdfPath}, página {localPage}: {result.Stderr}");
            var text = result.Stdout.Trim();
            if (string.IsNullOrWhiteSpace(text)) continue;
            var physicalPage = job.PageStart + localPage - 1;
            documents.Add(new OcrPageDocument(
                $"{job.JobId:N}-{localPage}", job.Project.ProjectId.ToString(), job.Project.ProjectCode,
                job.ExportId.ToString(), job.JobId.ToString(), job.BatchId, job.RecordKey, physicalPage,
                text, pdfPath, DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)));
        }
        await search.IndexAsync(documents, ct);
        log.LogInformation("OCR indexado en Meilisearch para Job {JobId}: {Pages} páginas", job.JobId, documents.Count);
    }
}
