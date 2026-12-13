using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Skaphe.Exporter.Api.Contracts;
using Skaphe.Exporter.Api.Data;
using Skaphe.Exporter.Api.Domain;

namespace Skaphe.Exporter.Api.Services;

public sealed class LeaseService(AppDbContext db, IConfiguration cfg, ExportStatusService status)
{
    public async Task<LeaseResponse?> TryLeaseAsync(WorkerLeaseRequest request, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("A scheduler transaction is required.");
        var agent = await db.Workers.FirstOrDefaultAsync(x => x.Id == request.AgentId, ct);
        if (agent is null || !agent.Enabled) return null;

        var activeForAgent = await db.ExportJobs.CountAsync(x => x.Status == "LEASED" && x.LeaseOwnerAgentId == request.AgentId, ct);

        var maxAttempts = cfg.GetValue("Scheduler:MaxAttempts", 3);
        var candidates = await db.ExportJobs.AsNoTracking()
            .Include(x => x.Export).ThenInclude(x => x.Project)
            .Where(x => x.Status == "PENDING" && x.Attempts < maxAttempts && x.Export.Project.Active)
            .OrderBy(x => x.CreatedAtUtc)
            .Take(50)
            .ToListAsync(ct);

        foreach (var candidate in candidates)
        {
            var project = JsonSerializer.Deserialize<Project>(candidate.Export.ProjectSnapshotJson)
                ?? throw new InvalidOperationException("Missing project snapshot.");
            if (project.StorageProfileId is Guid storageId)
                project.StorageProfile = await db.StorageProfiles.AsNoTracking().FirstOrDefaultAsync(x => x.Id == storageId, ct);
            if (request.CpuFreePercent < project.MinCpuFreePercent || request.RamFreePercent < project.MinRamFreePercent) continue;
            if (activeForAgent >= project.MaxConcurrentJobsPerWorker) continue;

            var activeWorkers = await db.ExportJobs.AsNoTracking()
                .Where(x => x.Status == "LEASED" && x.Export.ProjectId == project.Id && x.LeaseOwnerAgentId != null)
                .Select(x => x.LeaseOwnerAgentId!)
                .Distinct()
                .CountAsync(ct);
            var alreadyInProject = await db.ExportJobs.AnyAsync(x => x.Status == "LEASED" && x.Export.ProjectId == project.Id && x.LeaseOwnerAgentId == request.AgentId, ct);
            if (!alreadyInProject && activeWorkers >= project.MaxWorkers) continue;

            var leaseMinutes = cfg.GetValue("Scheduler:LeaseMinutes", 10);
            var now = DateTime.UtcNow;
            var until = now.AddMinutes(leaseMinutes);
            var token = Guid.NewGuid();
            var updated = await db.ExportJobs
                .Where(x => x.Id == candidate.Id && x.Status == "PENDING")
                .ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.Status, "LEASED")
                    .SetProperty(x => x.LeaseToken, token)
                    .SetProperty(x => x.LeaseOwnerAgentId, request.AgentId)
                    .SetProperty(x => x.LeaseUntilUtc, until)
                    .SetProperty(x => x.StartedAtUtc, now)
                    .SetProperty(x => x.Attempts, x => x.Attempts + 1), ct);
            if (updated != 1) continue;

            var leased = await db.ExportJobs.AsNoTracking()
                .Include(x => x.Export).ThenInclude(x => x.Project)
                .Include(x => x.ExportRecord)
                .FirstAsync(x => x.Id == candidate.Id, ct);

            await status.RefreshAsync(leased.ExportId, ct);
            var options = ApplyOverrides(project, leased.Export.OptionsJson, request.Platform);
            var sourcePdfPath = MapPathForPlatform(leased.Export.SourcePdfPath, project.StorageProfile, request.Platform);
            using var metadataDoc = JsonDocument.Parse(leased.ExportRecord.MetadataJson);
            return new LeaseResponse(
                leased.Id,
                leased.ExportId,
                leased.Export.BatchId,
                sourcePdfPath,
                leased.ExportRecord.RecordKey,
                leased.ExportRecord.PageStart,
                leased.ExportRecord.PageEnd,
                metadataDoc.RootElement.Clone(),
                options, token);
        }
        return null;
    }

    private static EffectiveProjectOptions ApplyOverrides(Project p, string optionsJson, string platform)
    {
        ExportOverrides? o = null;
        try { o = JsonSerializer.Deserialize<ExportOverrides>(optionsJson, new JsonSerializerOptions(JsonSerializerDefaults.Web)); } catch { }
        var outputRoot = p.OutputRoot;
        var stagingRoot = Path.Combine(p.OutputRoot, "staging");
        var sourceWindowsRoot = "";
        var sourceLinuxRoot = "";
        if (p.StorageProfile is { Enabled: true } storage)
        {
            var root = platform.Equals("Windows", StringComparison.OrdinalIgnoreCase) ? storage.WindowsRoot : storage.LinuxRoot;
            outputRoot = Path.Combine(root, (p.OutputRelativePath ?? "").Replace('/', Path.DirectorySeparatorChar));
            stagingRoot = Path.Combine(outputRoot, storage.StagingRelativePath.Replace('/', Path.DirectorySeparatorChar));
            sourceWindowsRoot = storage.SourceWindowsRoot;
            sourceLinuxRoot = storage.SourceLinuxRoot;
        }
        return new EffectiveProjectOptions(
            p.Id, p.Code, outputRoot, stagingRoot, sourceWindowsRoot, sourceLinuxRoot, p.FolderTemplate, p.FileNameTemplate,
            p.AllowApiOverrides ? o?.OcrMode ?? p.OcrMode : p.OcrMode,
            p.OcrLanguage, p.AutoRotate, p.Deskew, p.Clean,
            p.AllowApiOverrides ? o?.CompressionEnabled ?? p.CompressionEnabled : p.CompressionEnabled,
            p.CompressionProfile,
            p.AllowApiOverrides ? o?.PdfAProfile ?? p.PdfAProfile : p.PdfAProfile,
            p.RequirePdfAValidation,
            p.AllowApiOverrides ? o?.EmbedMetadata ?? p.EmbedMetadata : p.EmbedMetadata,
            p.AllowApiOverrides ? o?.EmbedXmp ?? p.EmbedXmp : p.EmbedXmp,
            p.MetadataMapJson,
            p.DeliveryProfileJson);
    }

    private static string MapPathForPlatform(string path, StorageProfile? storage, string platform)
    {
        if (storage is not { Enabled: true }) return path;
        var from = platform.Equals("Windows", StringComparison.OrdinalIgnoreCase) ? storage.SourceLinuxRoot : storage.SourceWindowsRoot;
        var to = platform.Equals("Windows", StringComparison.OrdinalIgnoreCase) ? storage.SourceWindowsRoot : storage.SourceLinuxRoot;
        if (string.IsNullOrWhiteSpace(from) || string.IsNullOrWhiteSpace(to) || !path.StartsWith(from, StringComparison.OrdinalIgnoreCase)) return path;
        return Path.Combine(to, path[from.Length..].TrimStart('/', '\\').Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar));
    }
}
