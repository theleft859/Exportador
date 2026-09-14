using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Skaphe.Exporter.Api.Contracts;
using Skaphe.Exporter.Api.Data;
using Skaphe.Exporter.Api.Domain;

namespace Skaphe.Exporter.Api.Services;

public sealed class ExportPlanner(AppDbContext db, IIndexSourceService indexSource)
{
    public async Task<ExportRequestEntity> CreateAsync(CreateExportRequest request, CancellationToken ct)
    {
        var project = await db.Projects.FirstOrDefaultAsync(x => x.Id == request.ProjectId, ct)
            ?? throw new KeyNotFoundException("Proyecto no encontrado.");
        if (!project.Active) throw new InvalidOperationException("El proyecto está inactivo.");
        if (string.IsNullOrWhiteSpace(request.BatchId)) throw new InvalidOperationException("batchId es obligatorio.");
        if (string.IsNullOrWhiteSpace(request.SourcePdfPath)) throw new InvalidOperationException("sourcePdfPath es obligatorio.");

        if (request.Options is not null && !project.AllowApiOverrides)
            throw new InvalidOperationException("El proyecto no permite sobrescribir opciones desde la API.");
        if (project.RequirePdfAValidation && (request.Options?.PdfAProfile ?? project.PdfAProfile).Equals("NONE", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("El proyecto requiere validación PDF/A; no se puede deshabilitar su perfil.");

        var rows = await indexSource.ReadAsync(project, request.BatchId, ct);
        if (rows.Count == 0) throw new InvalidOperationException("No se encontraron registros indexados para el lote.");

        foreach (var row in rows)
        {
            if (row.PageStart <= 0 || row.PageEnd < row.PageStart)
                throw new InvalidOperationException($"Rango inválido en registro {row.RecordKey}: {row.PageStart}-{row.PageEnd}");
        }

        var export = new ExportRequestEntity
        {
            ProjectSnapshotJson = JsonSerializer.Serialize(project),
            ProjectId = project.Id,
            BatchId = request.BatchId,
            SourcePdfPath = request.SourcePdfPath,
            OptionsJson = JsonSerializer.Serialize(request.Options ?? new ExportOverrides(null, null, null, null, null)),
            TotalJobs = rows.Count,
            Status = "QUEUED"
        };
        db.Exports.Add(export);

        foreach (var row in rows)
        {
            var snapshot = new ExportRecord
            {
                Export = export,
                RecordKey = row.RecordKey,
                PageStart = row.PageStart,
                PageEnd = row.PageEnd,
                MetadataJson = row.MetadataJson
            };
            db.ExportRecords.Add(snapshot);
            db.ExportJobs.Add(new ExportJob { Export = export, ExportRecord = snapshot });
        }

        await db.SaveChangesAsync(ct);
        return export;
    }
}
