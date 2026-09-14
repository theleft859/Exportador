using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Skaphe.Exporter.Api.Contracts;
using Skaphe.Exporter.Api.Data;
using Skaphe.Exporter.Api.Domain;
using Skaphe.Exporter.Api.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AppDbContext>(o => o.UseNpgsql(builder.Configuration.GetConnectionString("Default")));
builder.Services.AddScoped<IIndexSourceService, IndexSourceService>();
builder.Services.AddScoped<ExportPlanner>();
builder.Services.AddScoped<ExportStatusService>();
builder.Services.AddScoped<LeaseService>();
builder.Services.AddHostedService<LeaseReaperService>();
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod()));

var app = builder.Build();
app.UseCors();

app.Use(async (ctx, next) =>
{
    if (ctx.Request.Path == "/health") { await next(); return; }
    var workerWrite = ctx.Request.Method == "POST" && ctx.Request.Path.StartsWithSegments("/api/v1/workers");
    var header = workerWrite ? "X-Worker-Key" : "X-API-Key";
    var expected = builder.Configuration[workerWrite ? "Security:WorkerKey" : "Security:ApiKey"];
    if (string.IsNullOrWhiteSpace(expected) || !ctx.Request.Headers.TryGetValue(header, out var supplied) || supplied != expected)
    {
        ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
        await ctx.Response.WriteAsJsonAsync(new { error = "UNAUTHORIZED", message = $"Cabecera {header} inválida." });
        return;
    }
    await next();
});

await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.EnsureCreatedAsync();
}

app.MapGet("/health", () => Results.Ok(new { status = "ok", utc = DateTime.UtcNow, service = "Skaphe.Exporter.Api" }));

app.MapGet("/api/v1/projects", async (AppDbContext db) =>
    Results.Ok(await db.Projects.AsNoTracking().OrderBy(x => x.Code).ToListAsync()));

app.MapGet("/api/v1/projects/{id:guid}", async (Guid id, AppDbContext db) =>
    await db.Projects.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id) is { } p ? Results.Ok(p) : Results.NotFound());

app.MapPost("/api/v1/projects", async (ProjectUpsertRequest r, AppDbContext db) =>
{
    var p = new Project();
    ApplyProject(p, r);
    db.Projects.Add(p);
    await db.SaveChangesAsync();
    return Results.Created($"/api/v1/projects/{p.Id}", p);
});

app.MapPut("/api/v1/projects/{id:guid}", async (Guid id, ProjectUpsertRequest r, AppDbContext db) =>
{
    var p = await db.Projects.FindAsync(id);
    if (p is null) return Results.NotFound();
    ApplyProject(p, r);
    p.UpdatedAtUtc = DateTime.UtcNow;
    await db.SaveChangesAsync();
    return Results.Ok(p);
});

app.MapDelete("/api/v1/projects/{id:guid}", async (Guid id, AppDbContext db) =>
{
    var p = await db.Projects.FindAsync(id);
    if (p is null) return Results.NotFound();
    p.Active = false; p.UpdatedAtUtc = DateTime.UtcNow;
    await db.SaveChangesAsync();
    return Results.NoContent();
});

app.MapPost("/api/v1/index-records", async (IndexRecordRequest r, AppDbContext db) =>
{
    if (r.PageStart <= 0 || r.PageEnd < r.PageStart) return Results.BadRequest(new { error = "INVALID_PAGE_RANGE" });
    var exists = await db.IndexedRecords.FirstOrDefaultAsync(x => x.ProjectId == r.ProjectId && x.BatchId == r.BatchId && x.RecordKey == r.RecordKey);
    if (exists is null)
    {
        exists = new IndexedRecord { ProjectId = r.ProjectId, BatchId = r.BatchId, RecordKey = r.RecordKey };
        db.IndexedRecords.Add(exists);
    }
    exists.PageStart = r.PageStart; exists.PageEnd = r.PageEnd; exists.MetadataJson = r.Metadata.GetRawText();
    await db.SaveChangesAsync();
    return Results.Ok(exists);
});

app.MapGet("/api/v1/index-records", async (Guid projectId, string batchId, AppDbContext db) =>
    Results.Ok(await db.IndexedRecords.AsNoTracking().Where(x => x.ProjectId == projectId && x.BatchId == batchId).OrderBy(x => x.PageStart).ToListAsync()));

app.MapPost("/api/v1/exports", async (CreateExportRequest r, ExportPlanner planner) =>
{
    try
    {
        var e = await planner.CreateAsync(r, CancellationToken.None);
        return Results.Accepted($"/api/v1/exports/{e.Id}", e);
    }
    catch (KeyNotFoundException ex) { return Results.NotFound(new { error = ex.Message }); }
    catch (InvalidOperationException ex) { return Results.BadRequest(new { error = ex.Message }); }
});

app.MapGet("/api/v1/exports", async (AppDbContext db) =>
    Results.Ok(await db.Exports.AsNoTracking().Include(x => x.Project).OrderByDescending(x => x.RequestedAtUtc).Take(200).ToListAsync()));

app.MapGet("/api/v1/exports/{id:guid}", async (Guid id, AppDbContext db) =>
    await db.Exports.AsNoTracking().Include(x => x.Project).FirstOrDefaultAsync(x => x.Id == id) is { } e ? Results.Ok(e) : Results.NotFound());

app.MapGet("/api/v1/exports/{id:guid}/jobs", async (Guid id, AppDbContext db) =>
    Results.Ok(await db.ExportJobs.AsNoTracking().Include(x => x.ExportRecord).Where(x => x.ExportId == id).OrderBy(x => x.CreatedAtUtc).ToListAsync()));

app.MapPost("/api/v1/jobs/{id:guid}/retry", async (Guid id, AppDbContext db, ExportStatusService status) =>
{
    var job = await db.ExportJobs.FirstOrDefaultAsync(x => x.Id == id);
    if (job is null) return Results.NotFound();
    job.Status = "PENDING"; job.Error = null; job.LeaseOwnerAgentId = null; job.LeaseUntilUtc = null; job.CompletedAtUtc = null;
    await db.SaveChangesAsync();
    await status.RefreshAsync(job.ExportId);
    return Results.Ok(job);
});

app.MapPost("/api/v1/workers/register", async (WorkerRegisterRequest r, AppDbContext db, HttpContext http) =>
{
    var w = await db.Workers.FirstOrDefaultAsync(x => x.Id == r.AgentId);
    if (w is null)
    {
        w = new WorkerAgent { Id = r.AgentId, Hostname = r.Hostname, Version = r.Version, IpAddress = http.Connection.RemoteIpAddress?.ToString() };
        db.Workers.Add(w);
    }
    w.Hostname = r.Hostname; w.Version = r.Version; w.LastSeenAtUtc = DateTime.UtcNow; w.Status = w.Enabled ? "AVAILABLE" : "DISABLED";
    await db.SaveChangesAsync();
    return Results.Ok(w);
});

app.MapPost("/api/v1/workers/heartbeat", async (WorkerHeartbeatRequest r, AppDbContext db, HttpContext http) =>
{
    var w = await db.Workers.FirstOrDefaultAsync(x => x.Id == r.AgentId);
    if (w is null)
    {
        w = new WorkerAgent { Id = r.AgentId, FirstSeenAtUtc = DateTime.UtcNow };
        db.Workers.Add(w);
    }
    w.Hostname = r.Hostname; w.Version = r.Version; w.IpAddress = http.Connection.RemoteIpAddress?.ToString();
    w.CpuFreePercent = r.CpuFreePercent; w.RamFreePercent = r.RamFreePercent; w.CurrentJobs = r.CurrentJobs;
    w.Status = w.Enabled ? r.Status : "DISABLED"; w.LastError = r.LastError; w.LastSeenAtUtc = DateTime.UtcNow;
    await db.SaveChangesAsync();
    return Results.Ok(new { accepted = w.Enabled });
});

app.MapPost("/api/v1/workers/lease", async (WorkerLeaseRequest r, LeaseService lease) =>
{
    var job = await lease.TryLeaseAsync(r, CancellationToken.None);
    return job is null ? Results.NoContent() : Results.Ok(job);
});

app.MapPost("/api/v1/workers/jobs/{id:guid}/renew", async (Guid id, RenewJobRequest r, AppDbContext db, IConfiguration cfg) =>
{
    var leaseMinutes = cfg.GetValue("Scheduler:LeaseMinutes", 10);
    var updated = await db.ExportJobs
        .Where(x => x.Id == id && x.Status == "LEASED" && x.LeaseOwnerAgentId == r.AgentId)
        .ExecuteUpdateAsync(s => s.SetProperty(x => x.LeaseUntilUtc, DateTime.UtcNow.AddMinutes(leaseMinutes)));
    return updated == 1 ? Results.Ok(new { renewed = true }) : Results.Conflict(new { error = "LEASE_NOT_OWNED" });
});

app.MapPost("/api/v1/workers/jobs/{id:guid}/complete", async (Guid id, CompleteJobRequest r, AppDbContext db, ExportStatusService status) =>
{
    var job = await db.ExportJobs.FirstOrDefaultAsync(x => x.Id == id);
    if (job is null) return Results.NotFound();
    if (job.Status == "COMPLETED") return Results.Ok(job);
    if (job.LeaseOwnerAgentId != r.AgentId) return Results.Conflict(new { error = "LEASE_OWNER_MISMATCH" });
    job.Status = "COMPLETED"; job.OutputPath = r.OutputPath; job.Sha256 = r.Sha256; job.OutputBytes = r.OutputBytes;
    job.CompletedAtUtc = DateTime.UtcNow; job.LeaseUntilUtc = null; job.Error = null;
    await db.SaveChangesAsync();
    await status.RefreshAsync(job.ExportId);
    return Results.Ok(job);
});

app.MapPost("/api/v1/workers/jobs/{id:guid}/fail", async (Guid id, FailJobRequest r, AppDbContext db, ExportStatusService status, IConfiguration cfg) =>
{
    var job = await db.ExportJobs.FirstOrDefaultAsync(x => x.Id == id);
    if (job is null) return Results.NotFound();
    if (job.LeaseOwnerAgentId != r.AgentId) return Results.Conflict(new { error = "LEASE_OWNER_MISMATCH" });
    var maxAttempts = cfg.GetValue("Scheduler:MaxAttempts", 3);
    job.Error = r.Error.Length > 4000 ? r.Error[..4000] : r.Error;
    job.LeaseOwnerAgentId = null; job.LeaseUntilUtc = null;
    if (r.Retryable && job.Attempts < maxAttempts) job.Status = "PENDING";
    else { job.Status = "FAILED"; job.CompletedAtUtc = DateTime.UtcNow; }
    await db.SaveChangesAsync();
    await status.RefreshAsync(job.ExportId);
    return Results.Ok(job);
});

app.MapGet("/api/v1/workers", async (AppDbContext db) =>
    Results.Ok(await db.Workers.AsNoTracking().OrderByDescending(x => x.LastSeenAtUtc).ToListAsync()));

app.MapPut("/api/v1/workers/{id}/enabled/{enabled:bool}", async (string id, bool enabled, AppDbContext db) =>
{
    var w = await db.Workers.FirstOrDefaultAsync(x => x.Id == id);
    if (w is null) return Results.NotFound();
    w.Enabled = enabled; w.Status = enabled ? "AVAILABLE" : "DISABLED"; await db.SaveChangesAsync();
    return Results.Ok(w);
});

app.MapGet("/api/v1/dashboard", async (AppDbContext db, IConfiguration cfg) =>
{
    var offlineCutoff = DateTime.UtcNow.AddSeconds(-cfg.GetValue("Scheduler:WorkerOfflineSeconds", 90));
    var result = new
    {
        projects = await db.Projects.CountAsync(x => x.Active),
        exportsQueued = await db.Exports.CountAsync(x => x.Status == "QUEUED"),
        exportsProcessing = await db.Exports.CountAsync(x => x.Status == "PROCESSING"),
        jobsPending = await db.ExportJobs.CountAsync(x => x.Status == "PENDING"),
        jobsLeased = await db.ExportJobs.CountAsync(x => x.Status == "LEASED"),
        jobsFailed = await db.ExportJobs.CountAsync(x => x.Status == "FAILED"),
        workersOnline = await db.Workers.CountAsync(x => x.Enabled && x.LastSeenAtUtc >= offlineCutoff),
        workersOffline = await db.Workers.CountAsync(x => x.LastSeenAtUtc < offlineCutoff)
    };
    return Results.Ok(result);
});

app.Run();

static void ApplyProject(Project p, ProjectUpsertRequest r)
{
    p.Code = r.Code.Trim(); p.Name = r.Name.Trim(); p.Active = r.Active;
    p.OutputRoot = r.OutputRoot.Trim(); p.FolderTemplate = r.FolderTemplate; p.FileNameTemplate = r.FileNameTemplate;
    p.IndexSourceType = r.IndexSourceType; p.IndexConnectionKey = r.IndexConnectionKey; p.IndexQuery = r.IndexQuery;
    p.OcrMode = r.OcrMode.ToUpperInvariant(); p.OcrLanguage = r.OcrLanguage; p.AutoRotate = r.AutoRotate; p.Deskew = r.Deskew; p.Clean = r.Clean;
    p.CompressionEnabled = r.CompressionEnabled; p.CompressionProfile = r.CompressionProfile;
    p.PdfAProfile = r.PdfAProfile.ToUpperInvariant(); p.RequirePdfAValidation = r.RequirePdfAValidation;
    p.EmbedMetadata = r.EmbedMetadata; p.EmbedXmp = r.EmbedXmp; p.MetadataMapJson = string.IsNullOrWhiteSpace(r.MetadataMapJson) ? "{}" : r.MetadataMapJson;
    p.MinCpuFreePercent = Math.Clamp(r.MinCpuFreePercent, 0, 100); p.MinRamFreePercent = Math.Clamp(r.MinRamFreePercent, 0, 100);
    p.MaxWorkers = Math.Max(1, r.MaxWorkers); p.MaxConcurrentJobsPerWorker = Math.Max(1, r.MaxConcurrentJobsPerWorker); p.AllowApiOverrides = r.AllowApiOverrides;
}
