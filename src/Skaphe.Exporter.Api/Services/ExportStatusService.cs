using Microsoft.EntityFrameworkCore;
using Skaphe.Exporter.Api.Data;

namespace Skaphe.Exporter.Api.Services;

public sealed class ExportStatusService(AppDbContext db, WebhookDispatcher webhooks)
{
    public async Task RefreshAsync(Guid exportId, CancellationToken ct = default)
    {
        var export = await db.Exports.FirstOrDefaultAsync(x => x.Id == exportId, ct);
        if (export is null) return;
        var previous = export.Status;
        var jobs = await db.ExportJobs.AsNoTracking().Where(x => x.ExportId == exportId).Select(x => x.Status).ToListAsync(ct);
        export.TotalJobs = jobs.Count;
        export.CompletedJobs = jobs.Count(x => x == "COMPLETED");
        export.FailedJobs = jobs.Count(x => x == "FAILED");
        if (export.Status == "CANCELLED")
        {
            export.CompletedAtUtc ??= DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            return;
        }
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
        if (previous != export.Status && !string.IsNullOrWhiteSpace(export.CallbackUrl))
            await webhooks.EnqueueAsync(new WebhookEvent(
                Guid.NewGuid(), export.Id, export.BatchId, export.Status,
                export.TotalJobs, export.CompletedJobs, export.FailedJobs,
                export.RequestedAtUtc, null, export.CompletedAtUtc, null,
                export.CallbackUrl, export.CallbackSecret,
                null, ToIndexAiStatus(export.Status)));
    }

    private static string ToIndexAiStatus(string status) => status switch
    {
        "QUEUED" => "X",
        "PROCESSING" => "B",
        "COMPLETED" => "T",
        "COMPLETED_WITH_ERRORS" => "N",
        "FAILED" => "F",
        "CANCELLED" => "O",
        _ => "X"
    };
}
