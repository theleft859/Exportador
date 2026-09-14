using Microsoft.EntityFrameworkCore;
using Skaphe.Exporter.Api.Data;

namespace Skaphe.Exporter.Api.Services;

public sealed class LeaseReaperService(IServiceScopeFactory scopes, IConfiguration cfg, ILogger<LeaseReaperService> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromSeconds(cfg.GetValue("Scheduler:ReaperIntervalSeconds", 30));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                await using var tx = await MutationLock.AcquireAsync(db, stoppingToken);
                var status = scope.ServiceProvider.GetRequiredService<ExportStatusService>();
                var maxAttempts = cfg.GetValue("Scheduler:MaxAttempts", 3);
                var now = DateTime.UtcNow;

                var expired = await db.ExportJobs.Where(x => x.Status == "LEASED" && x.LeaseUntilUtc < now).ToListAsync(stoppingToken);
                var affected = new HashSet<Guid>();
                foreach (var job in expired)
                {
                    affected.Add(job.ExportId);
                    job.LeaseOwnerAgentId = null;
                    job.LeaseToken = null;
                    job.LeaseUntilUtc = null;
                    job.Error = "Lease vencido: el agente no confirmó el trabajo dentro del tiempo permitido.";
                    job.Status = job.Attempts >= maxAttempts ? "FAILED" : "PENDING";
                    if (job.Status == "FAILED") job.CompletedAtUtc = now;
                }

                var offlineSeconds = cfg.GetValue("Scheduler:WorkerOfflineSeconds", 90);
                var cutoff = now.AddSeconds(-offlineSeconds);
                await db.Workers.Where(x => x.LastSeenAtUtc < cutoff && x.Status != "OFFLINE")
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, "OFFLINE"), stoppingToken);

                await db.SaveChangesAsync(stoppingToken);
                foreach (var id in affected) await status.RefreshAsync(id, stoppingToken);
                if (affected.Count > 0)
                {
                    db.AuditEvents.Add(new Domain.AuditEvent { Actor = "scheduler", Action = "LEASE_EXPIRED", Resource = string.Join(",", affected), StatusCode = 200 });
                    await db.SaveChangesAsync(stoppingToken);
                }
                await tx.CommitAsync(stoppingToken);
            }
            catch (Exception ex) { log.LogError(ex, "Error ejecutando LeaseReaper"); }

            await Task.Delay(interval, stoppingToken);
        }
    }
}
