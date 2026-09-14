using Microsoft.EntityFrameworkCore;
using Skaphe.Exporter.Api.Data;

namespace Skaphe.Exporter.Api.Services;

public sealed class ExportStatusService(AppDbContext db)
{
    public async Task RefreshAsync(Guid exportId, CancellationToken ct = default)
    {
        var export = await db.Exports.FirstOrDefaultAsync(x => x.Id == exportId, ct);
        if (export is null) return;
        var jobs = await db.ExportJobs.AsNoTracking().Where(x => x.ExportId == exportId).Select(x => x.Status).ToListAsync(ct);
        export.TotalJobs = jobs.Count;
        export.CompletedJobs = jobs.Count(x => x == "COMPLETED");
        export.FailedJobs = jobs.Count(x => x == "FAILED");
        var inProgress = jobs.Any(x => x is "LEASED");
        var pending = jobs.Any(x => x is "PENDING");

        if (jobs.Count > 0 && export.CompletedJobs + export.FailedJobs == jobs.Count)
        {
            export.Status = export.FailedJobs == 0 ? "COMPLETED" : export.CompletedJobs > 0 ? "COMPLETED_WITH_ERRORS" : "FAILED";
            export.CompletedAtUtc = DateTime.UtcNow;
        }
        else if (inProgress || export.CompletedJobs > 0 || export.FailedJobs > 0)
        {
            export.CompletedAtUtc = null;
            export.Status = "PROCESSING";
        }
        else if (pending)
        {
            export.CompletedAtUtc = null;
            export.Status = "QUEUED";
        }
        await db.SaveChangesAsync(ct);
    }
}
