using System.Text.Json;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Skaphe.Exporter.Api.Contracts;
using Skaphe.Exporter.Api.Data;
using Skaphe.Exporter.Api.Domain;
using Skaphe.Exporter.Api.Services;

var builder = WebApplication.CreateBuilder(args);
if (builder.Environment.IsDevelopment()) builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true);
builder.Configuration.AddEnvironmentVariables().AddCommandLine(args);

builder.Services.AddDbContext<AppDbContext>(o => o.UseNpgsql(builder.Configuration.GetConnectionString("Default")));
builder.Services.AddScoped<IIndexSourceService, IndexSourceService>();
builder.Services.AddScoped<ExportPlanner>();
builder.Services.AddScoped<ExportStatusService>();
builder.Services.AddHttpClient("webhook", client => client.Timeout = TimeSpan.FromSeconds(builder.Configuration.GetValue("Webhook:TimeoutSeconds", 15)));
builder.Services.AddSingleton<WebhookDispatcher>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<WebhookDispatcher>());
builder.Services.AddScoped<LeaseService>();
builder.Services.AddHostedService<LeaseReaperService>();
ApiSecurity.Configure(builder);
var app = builder.Build();
app.UseExceptionHandler(handler => handler.Run(async ctx =>
{
    var ex = ctx.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerFeature>()?.Error;
    if (ex is not null) app.Logger.LogError(ex, "Unhandled API error {TraceId}", ctx.TraceIdentifier);
    ctx.Response.StatusCode = ex is BadHttpRequestException ? 400 : ex is DbUpdateException { InnerException: Npgsql.PostgresException { SqlState: "23505" } } ? 409 : 500;
    var code = ctx.Response.StatusCode == 400 ? "INVALID_REQUEST" : ctx.Response.StatusCode == 409 ? "DUPLICATE_RECORD" : "INTERNAL_ERROR";
    var detail = app.Environment.IsDevelopment() ? ex?.GetBaseException().Message : null;
    await ctx.Response.WriteAsJsonAsync(new { error = code, traceId = ctx.TraceIdentifier, detail });
}));
app.UseMiddleware<RequestAuditMiddleware>();
app.UseCors();
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseAuthentication();
app.Use(ApiSecurity.Authenticate);
app.Use(ApiSecurity.Mutate);
await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    if (app.Configuration.GetValue<bool>("Database:ApplyMigrations")) await db.Database.MigrateAsync();
}

app.MapGet("/health", () => Results.Ok(new { status = "ok", utc = DateTime.UtcNow, service = "Skaphe.Exporter.Api" }));

var api = app.MapGroup("").AddEndpointFilter<InputValidation>();

api.MapGet("/api/v1/projects", async (AppDbContext db) =>
    Results.Ok(await db.Projects.AsNoTracking().OrderBy(x => x.Code).ToListAsync()));

api.MapGet("/api/v1/projects/{id:guid}", async (Guid id, AppDbContext db) =>
    await db.Projects.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id) is { } p ? Results.Ok(p) : Results.NotFound());

api.MapPost("/api/v1/projects", async (ProjectUpsertRequest r, AppDbContext db) =>
{
    var p = new Project();
    ApplyProject(p, r);
    db.Projects.Add(p);
    await db.SaveChangesAsync();
    return Results.Created($"/api/v1/projects/{p.Id}", p);
});

api.MapPut("/api/v1/projects/{id:guid}", async (Guid id, ProjectUpsertRequest r, AppDbContext db) =>
{
    var p = await db.Projects.FindAsync(id);
    if (p is null) return Results.NotFound();
    ApplyProject(p, r);
    p.UpdatedAtUtc = DateTime.UtcNow;
    await db.SaveChangesAsync();
    return Results.Ok(p);
});

api.MapDelete("/api/v1/projects/{id:guid}", async (Guid id, AppDbContext db) =>
{
    var p = await db.Projects.FindAsync(id);
    if (p is null) return Results.NotFound();
    p.Active = false; p.UpdatedAtUtc = DateTime.UtcNow;
    await db.SaveChangesAsync();
    return Results.NoContent();
});

api.MapPost("/api/v1/index-records", async (IndexRecordRequest r, AppDbContext db) =>
{
    var project = await db.Projects.FirstOrDefaultAsync(x => x.Id == r.ProjectId);
    if (project is null) return Results.NotFound(new { error = "PROJECT_NOT_FOUND" });
    if (r.PageStart <= 0 || r.PageEnd < r.PageStart) return Results.BadRequest(new { error = "INVALID_PAGE_RANGE" });
    if (project.EmbedMetadata && (!r.Metadata.ValueKind.Equals(JsonValueKind.Object) || !r.Metadata.TryGetProperty("pdfMetadata", out var pdfMetadata) || pdfMetadata.ValueKind != JsonValueKind.Object || !pdfMetadata.TryGetProperty("native", out var native) || native.ValueKind != JsonValueKind.Object || !pdfMetadata.TryGetProperty("additional", out var additional) || additional.ValueKind != JsonValueKind.Object))
        return Results.BadRequest(new { error = "PDF_METADATA_REQUIRED", detail = "El proyecto tiene Incrustar metadata activo; cada división debe incluir pdfMetadata.native y pdfMetadata.additional." });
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

api.MapGet("/api/v1/index-records", async (Guid projectId, string batchId, AppDbContext db) =>
    Results.Ok(await db.IndexedRecords.AsNoTracking().Where(x => x.ProjectId == projectId && x.BatchId == batchId).OrderBy(x => x.PageStart).ToListAsync()));

api.MapPost("/api/v1/exports", async (CreateExportRequest r, ExportPlanner planner, WebhookDispatcher webhooks) =>
{
    try
    {
        var e = await planner.CreateAsync(r, CancellationToken.None);
        if (!string.IsNullOrWhiteSpace(e.CallbackUrl))
            await webhooks.EnqueueAsync(new WebhookEvent(Guid.NewGuid(), e.Id, e.BatchId, e.Status, e.TotalJobs, e.CompletedJobs, e.FailedJobs, e.RequestedAtUtc, null, e.CompletedAtUtc, null, e.CallbackUrl, e.CallbackSecret));
        return Results.Accepted($"/api/v1/exports/{e.Id}", e);
    }
    catch (KeyNotFoundException ex) { return Results.NotFound(new { error = ex.Message }); }
    catch (InvalidOperationException ex) { return Results.BadRequest(new { error = ex.Message }); }
});

api.MapPost("/api/v1/ocr-direct", async (DirectOcrRequest r, AppDbContext db, CancellationToken ct) =>
{
    var sourceProject = await db.Projects.AsNoTracking().FirstOrDefaultAsync(x => x.Id == r.ProjectId, ct);
    if (sourceProject is null) return Results.NotFound(new { error = "PROJECT_NOT_FOUND" });
    if (!sourceProject.Active) return Results.BadRequest(new { error = "PROJECT_INACTIVE" });
    var batchId = "OCR-" + DateTime.UtcNow.ToString("yyyyMMddHHmmss") + "-" + Guid.NewGuid().ToString("N")[..8];
    var project = JsonSerializer.Deserialize<Project>(JsonSerializer.Serialize(sourceProject))!;
    project.OutputRoot = r.OutputRoot.Trim(); project.FolderTemplate = ""; project.FileNameTemplate = "{RECORD_KEY}.pdf";
    if (r.ReplaceOriginal)
        project.DeliveryProfileJson = "{\"emitManifest\":false,\"emitMetadataJson\":false,\"emitTextArtifacts\":false,\"emitQualityReport\":false,\"emitExceptions\":false,\"emitMetadataXml\":false,\"replaceOriginal\":true}";
    project.OcrMode = "ALWAYS"; project.OcrLanguage = r.OcrLanguage; project.EmbedMetadata = false; project.EmbedXmp = false;
    project.PdfAProfile = "NONE"; project.CompressionEnabled = false; project.MaxWorkers = r.MaxWorkers; project.MaxConcurrentJobsPerWorker = r.MaxConcurrentJobsPerWorker;
    var exports = new List<ExportRequestEntity>();
    var records = new List<ExportRecord>();
    var jobs = new List<ExportJob>();
    foreach (var rawPath in r.PdfPaths.Select(x => x.Trim()).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
    {
        var path = rawPath;
        var name = Path.GetFileNameWithoutExtension(path);
        if (string.IsNullOrWhiteSpace(name)) continue;
        var export = new ExportRequestEntity { ProjectId = sourceProject.Id, ProjectSnapshotJson = JsonSerializer.Serialize(project), BatchId = batchId, SourcePdfPath = path, TotalJobs = 1, Status = "QUEUED" };
        var record = new ExportRecord { Export = export, RecordKey = name, PageStart = 1, PageEnd = int.MaxValue, MetadataJson = "{}" };
        records.Add(record);
        jobs.Add(new ExportJob { Export = export, ExportRecord = record, Status = "PENDING" });
        exports.Add(export);
    }
    if (exports.Count == 0) return Results.BadRequest(new { error = "NO_VALID_PDF_PATHS" });
    db.Exports.AddRange(exports); db.ExportRecords.AddRange(records); db.ExportJobs.AddRange(jobs); await db.SaveChangesAsync(ct);
    return Results.Ok(new { batchId, total = exports.Count, exportIds = exports.Select(x => x.Id) });
});

api.MapGet("/api/v1/exports", async (AppDbContext db) =>
    Results.Ok(await db.Exports.AsNoTracking().Include(x => x.Project).OrderByDescending(x => x.RequestedAtUtc).Take(200).ToListAsync()));

api.MapGet("/api/v1/exports/{id:guid}", async (Guid id, AppDbContext db) =>
    await db.Exports.AsNoTracking().Include(x => x.Project).FirstOrDefaultAsync(x => x.Id == id) is { } e ? Results.Ok(e) : Results.NotFound());

api.MapGet("/api/v1/exports/{id:guid}/jobs", async (Guid id, AppDbContext db) =>
    Results.Ok(await (from job in db.ExportJobs.AsNoTracking()
                      join worker in db.Workers.AsNoTracking() on job.LeaseOwnerAgentId equals worker.Id into workers
                      from worker in workers.DefaultIfEmpty()
                      where job.ExportId == id
                      orderby job.CreatedAtUtc
                      select new
                      {
                          job.Id, job.Status, job.Attempts, job.LeaseOwnerAgentId,
                          job.LeaseUntilUtc, job.StartedAtUtc, job.CompletedAtUtc,
                          job.OutputPath, job.Sha256, job.OutputBytes, job.Error,
                          ExportRecord = new { job.ExportRecord.RecordKey, job.ExportRecord.PageStart, job.ExportRecord.PageEnd },
                          Worker = worker == null ? null : new { worker.Id, worker.Hostname, worker.Version, worker.Status }
                      }).ToListAsync()));

api.MapPost("/api/v1/exports/{id:guid}/cancel", async (Guid id, AppDbContext db, ExportStatusService status) =>
{
    var export = await db.Exports.FirstOrDefaultAsync(x => x.Id == id);
    if (export is null) return Results.NotFound();
    if (export.Status == "CANCELLED") return Results.Ok(export);
    if (export.Status == "COMPLETED") return Results.Conflict(new { error = "COMPLETED_EXPORT_CANNOT_CANCEL" });

    var jobs = await db.ExportJobs.Where(x => x.ExportId == id && (x.Status == "PENDING" || x.Status == "LEASED")).ToListAsync();
    foreach (var job in jobs)
    {
        job.Status = "CANCELLED";
        job.Error = "Cancelado por el usuario.";
        job.LeaseOwnerAgentId = null;
        job.LeaseToken = null;
        job.LeaseUntilUtc = null;
        job.CompletedAtUtc = DateTime.UtcNow;
    }
    export.Status = "CANCELLED";
    export.CompletedAtUtc = DateTime.UtcNow;
    await db.SaveChangesAsync();
    export.TotalJobs = await db.ExportJobs.CountAsync(x => x.ExportId == id);
    export.CompletedJobs = await db.ExportJobs.CountAsync(x => x.ExportId == id && x.Status == "COMPLETED");
    export.FailedJobs = await db.ExportJobs.CountAsync(x => x.ExportId == id && x.Status == "FAILED");
    await db.SaveChangesAsync();
    return Results.Ok(export);
});

api.MapPost("/api/v1/jobs/{id:guid}/retry", async (Guid id, AppDbContext db, ExportStatusService status) =>
{
    var job = await db.ExportJobs.FirstOrDefaultAsync(x => x.Id == id);
    if (job is null) return Results.NotFound();
    if (job.Status != "FAILED") return Results.Conflict(new { error = "ONLY_FAILED_JOBS_CAN_RETRY" });
    job.Attempts = 0; job.LeaseToken = null; job.StartedAtUtc = null;
    job.Status = "PENDING"; job.Error = null; job.LeaseOwnerAgentId = null; job.LeaseUntilUtc = null; job.CompletedAtUtc = null;
    await db.SaveChangesAsync();
    await status.RefreshAsync(job.ExportId);
    return Results.Ok(job);
});

api.MapPost("/api/v1/exports/{id:guid}/retry", async (Guid id, string? mode, AppDbContext db, ExportStatusService status) =>
{
    var export = await db.Exports.FirstOrDefaultAsync(x => x.Id == id);
    if (export is null) return Results.NotFound();
    // "all" reencola todo lo que no terminó correctamente; completed jobs are
    // preserved to avoid overwriting valid PDFs in the destination.
    var jobs = await db.ExportJobs.Where(x => x.ExportId == id && (mode == "all" && x.Status != "COMPLETED" || mode != "all" && x.Status == "FAILED")).ToListAsync();
    if (jobs.Count == 0) return Results.Conflict(new { error = "NO_RETRYABLE_JOBS" });
    foreach (var job in jobs)
    {
        job.Attempts = 0; job.LeaseToken = null; job.StartedAtUtc = null; job.Status = "PENDING";
        job.Error = null; job.LeaseOwnerAgentId = null; job.LeaseUntilUtc = null; job.CompletedAtUtc = null;
    }
    export.Status = "QUEUED"; export.CompletedAtUtc = null;
    await db.SaveChangesAsync();
    await status.RefreshAsync(id);
    return Results.Ok(new { exportId = id, retried = jobs.Count, mode = mode == "all" ? "all" : "failed" });
});

api.MapPost("/api/v1/workers/register", async (WorkerRegisterRequest r, AppDbContext db, HttpContext http) =>
{
    var w = await db.Workers.FirstOrDefaultAsync(x => x.Id == r.AgentId);
    if (w is null)
    {
        w = new WorkerAgent { Id = r.AgentId, Hostname = r.Hostname, Version = r.Version, Platform = r.Platform, IpAddress = http.Connection.RemoteIpAddress?.ToString() };
        db.Workers.Add(w);
    }
    w.Hostname = r.Hostname; w.Version = r.Version; w.Platform = r.Platform; w.LastSeenAtUtc = DateTime.UtcNow; w.Status = w.Enabled ? "AVAILABLE" : "DISABLED";
    await db.SaveChangesAsync();
    return Results.Ok(w);
}).AllowAnonymous();

api.MapPost("/api/v1/workers/heartbeat", async (WorkerHeartbeatRequest r, AppDbContext db, HttpContext http) =>
{
    var w = await db.Workers.FirstOrDefaultAsync(x => x.Id == r.AgentId);
    if (w is null)
    {
        w = new WorkerAgent { Id = r.AgentId, FirstSeenAtUtc = DateTime.UtcNow };
        db.Workers.Add(w);
    }
    w.Hostname = r.Hostname; w.Version = r.Version; w.Platform = r.Platform; w.IpAddress = http.Connection.RemoteIpAddress?.ToString();
    w.CpuFreePercent = r.CpuFreePercent; w.RamFreePercent = r.RamFreePercent; w.CurrentJobs = r.CurrentJobs;
    w.Status = w.Enabled ? r.Status : "DISABLED"; w.LastError = r.LastError; w.LastSeenAtUtc = DateTime.UtcNow;
    await db.SaveChangesAsync();
    return Results.Ok(new { accepted = w.Enabled });
}).AllowAnonymous();

api.MapPost("/api/v1/workers/lease", async (WorkerLeaseRequest r, LeaseService lease) =>
{
    var job = await lease.TryLeaseAsync(r, CancellationToken.None);
    return job is null ? Results.NoContent() : Results.Ok(job);
}).AllowAnonymous();

api.MapPost("/api/v1/workers/jobs/{id:guid}/renew", async (Guid id, RenewJobRequest r, AppDbContext db, IConfiguration cfg) =>
{
    var leaseMinutes = cfg.GetValue("Scheduler:LeaseMinutes", 10);
    var updated = await db.ExportJobs
        .Where(x => x.Id == id && x.Status == "LEASED" && x.LeaseOwnerAgentId == r.AgentId && x.LeaseToken == r.LeaseToken && x.LeaseUntilUtc > DateTime.UtcNow)
        .ExecuteUpdateAsync(s => s.SetProperty(x => x.LeaseUntilUtc, DateTime.UtcNow.AddMinutes(leaseMinutes)));
    return updated == 1 ? Results.Ok(new { renewed = true }) : Results.Conflict(new { error = "LEASE_NOT_OWNED" });
});

api.MapPost("/api/v1/workers/jobs/{id:guid}/complete", async (Guid id, CompleteJobRequest r, AppDbContext db, ExportStatusService status, IConfiguration cfg, CancellationToken ct) =>
{
    var job = await db.ExportJobs.Include(x => x.Export).ThenInclude(x => x.Project).ThenInclude(x => x.StorageProfile).FirstOrDefaultAsync(x => x.Id == id);
    if (job is null) return Results.NotFound();
    if (job.Status == "COMPLETED" && job.LeaseOwnerAgentId == r.AgentId && job.LeaseToken == r.LeaseToken && job.Sha256 == r.Sha256 && job.OutputPath == r.OutputPath && job.OutputBytes == r.OutputBytes) return Results.Ok(job);
    if (job.Status != "LEASED" || job.LeaseOwnerAgentId != r.AgentId || job.LeaseToken != r.LeaseToken || job.LeaseUntilUtc <= DateTime.UtcNow) return Results.Conflict(new { error = "LEASE_OWNER_MISMATCH" });
    var project = job.Export.Project;
    var storage = project.StorageProfile;
    var replaceOriginal = false;
    try
    {
        using var delivery = JsonDocument.Parse(project.DeliveryProfileJson ?? "{}");
        replaceOriginal = delivery.RootElement.TryGetProperty("replaceOriginal", out var flag) && flag.ValueKind == JsonValueKind.True;
    }
    catch { }
    if (replaceOriginal)
    {
        // In this mode the Windows worker has already replaced the source atomically.
        // The API may not be able to read a Windows UNC path from its Linux container,
        // so completion is acknowledged after lease ownership validation only.
        if (!Path.IsPathRooted(r.OutputPath)) return Results.BadRequest(new { error = "ORIGINAL_OUTPUT_INVALID" });
        job.Status = "COMPLETED"; job.OutputPath = r.OutputPath; job.Sha256 = r.Sha256; job.OutputBytes = r.OutputBytes;
        job.CompletedAtUtc = DateTime.UtcNow; job.LeaseUntilUtc = null; job.Error = null;
        await db.SaveChangesAsync();
        await status.RefreshAsync(job.ExportId);
        return Results.Ok(job);
    }
    var stagingRoot = storage is { Enabled: true }
        ? Path.Combine(storage.LinuxRoot, storage.StagingRelativePath.Replace('/', Path.DirectorySeparatorChar))
        : cfg["Storage:ApiStagingRoot"];
    if (string.IsNullOrWhiteSpace(stagingRoot)) return Results.Problem("No hay staging configurado para el proyecto.", statusCode: 500);
    var staging = Path.GetFullPath(stagingRoot).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
    var reportedPath = r.OutputPath;
    var workerWindowsRoot = storage is { Enabled: true } && !string.IsNullOrWhiteSpace(storage.WindowsRoot)
        ? Path.Combine(storage.WindowsRoot, storage.StagingRelativePath.Replace('/', Path.DirectorySeparatorChar))
        : cfg["Storage:WorkerWindowsStagingRoot"];
    if (!string.IsNullOrWhiteSpace(workerWindowsRoot) && reportedPath.StartsWith(workerWindowsRoot, StringComparison.OrdinalIgnoreCase))
        reportedPath = Path.Combine(stagingRoot, reportedPath[workerWindowsRoot.Length..].TrimStart('/', '\\').Replace('\\', Path.DirectorySeparatorChar));
    var reported = Path.GetFullPath(reportedPath);
    if (!reported.StartsWith(staging, StringComparison.OrdinalIgnoreCase) || !File.Exists(reported)) return Results.BadRequest(new { error = "STAGING_OUTPUT_INVALID" });
    var actualInfo = new FileInfo(reported);
    if (actualInfo.Length != r.OutputBytes || r.OutputBytes <= 0)
        return Results.BadRequest(new { error = "STAGING_OUTPUT_SIZE_MISMATCH", expected = r.OutputBytes, actual = actualInfo.Length });
    await using (var stream = File.OpenRead(reported))
    {
        var actualHash = Convert.ToHexString(await SHA256.HashDataAsync(stream, ct));
        if (!actualHash.Equals(r.Sha256, StringComparison.OrdinalIgnoreCase))
            return Results.BadRequest(new { error = "STAGING_OUTPUT_HASH_MISMATCH", expected = r.Sha256, actual = actualHash });
    }
    var relative = Path.GetRelativePath(staging, reported)
        .Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
    if (relative.Length < 3) return Results.BadRequest(new { error = "STAGING_OUTPUT_INVALID" });
    var configuredRoot = project.OutputRoot;
    if (project.StorageProfile is { Enabled: true } profile)
        configuredRoot = Path.Combine(profile.LinuxRoot, (project.OutputRelativePath ?? "").Replace('/', Path.DirectorySeparatorChar));
    var manifest = Directory.GetFiles(Path.GetDirectoryName(reported)!, "*.manifest.json").SingleOrDefault();
    if (manifest is not null)
    {
        var manifestError = await ValidateManifestAsync(manifest, Path.GetDirectoryName(reported)!, ct);
        if (manifestError is not null) return Results.BadRequest(new { error = "MANIFEST_VALIDATION_FAILED", detail = manifestError });
    }
    var finalPath = Path.Combine(new[] { Path.GetFullPath(configuredRoot) }.Concat(relative.Skip(2)).ToArray());
    Directory.CreateDirectory(Path.GetDirectoryName(finalPath)!);
    if (File.Exists(finalPath)) return Results.Conflict(new { error = "FINAL_OUTPUT_EXISTS", path = finalPath });
    File.Move(reported, finalPath);
    // Publish the complete delivery package together with the PDF. Auxiliary
    // files are intentionally kept beside the PDF so manifests and evidence
    // cannot become detached from the object they describe.
    foreach (var auxiliary in Directory.GetFiles(Path.GetDirectoryName(reported)!)
        .Where(x => !x.Equals(reported, StringComparison.OrdinalIgnoreCase) &&
                    !x.EndsWith(".lock", StringComparison.OrdinalIgnoreCase) &&
                    !x.EndsWith(".receipt.json", StringComparison.OrdinalIgnoreCase)))
    {
        var auxiliaryFinal = Path.Combine(Path.GetDirectoryName(finalPath)!, Path.GetFileName(auxiliary));
        if (File.Exists(auxiliaryFinal)) return Results.Conflict(new { error = "FINAL_AUXILIARY_EXISTS", path = auxiliaryFinal });
        File.Move(auxiliary, auxiliaryFinal);
    }
    job.Status = "COMPLETED"; job.OutputPath = finalPath; job.Sha256 = r.Sha256; job.OutputBytes = r.OutputBytes;
    job.CompletedAtUtc = DateTime.UtcNow; job.LeaseUntilUtc = null; job.Error = null;
    await db.SaveChangesAsync();
    await status.RefreshAsync(job.ExportId);
    return Results.Ok(job);
});

api.MapPost("/api/v1/workers/jobs/{id:guid}/fail", async (Guid id, FailJobRequest r, AppDbContext db, ExportStatusService status, IConfiguration cfg) =>
{
    var job = await db.ExportJobs.FirstOrDefaultAsync(x => x.Id == id);
    if (job is null) return Results.NotFound();
    if (job.Status != "LEASED" || job.LeaseOwnerAgentId != r.AgentId || job.LeaseToken != r.LeaseToken || job.LeaseUntilUtc <= DateTime.UtcNow) return Results.Conflict(new { error = "LEASE_OWNER_MISMATCH" });
    var maxAttempts = cfg.GetValue("Scheduler:MaxAttempts", 3);
    job.Error = r.Error.Length > 4000 ? r.Error[..4000] : r.Error;
    job.LeaseOwnerAgentId = null; job.LeaseToken = null; job.LeaseUntilUtc = null;
    if (r.Retryable && job.Attempts < maxAttempts) job.Status = "PENDING";
    else { job.Status = "FAILED"; job.CompletedAtUtc = DateTime.UtcNow; }
    await db.SaveChangesAsync();
    await status.RefreshAsync(job.ExportId);
    return Results.Ok(job);
});

api.MapGet("/api/v1/workers", async (AppDbContext db) =>
    Results.Ok(await db.Workers.AsNoTracking().OrderByDescending(x => x.LastSeenAtUtc).ToListAsync()));

api.MapPut("/api/v1/workers/{id}/enabled/{enabled:bool}", async (string id, bool enabled, AppDbContext db) =>
{
    var w = await db.Workers.FirstOrDefaultAsync(x => x.Id == id);
    if (w is null) return Results.NotFound();
    w.Enabled = enabled; w.Status = enabled ? "AVAILABLE" : "DISABLED"; await db.SaveChangesAsync();
    return Results.Ok(w);
});

api.MapGet("/api/v1/dashboard", async (AppDbContext db, IConfiguration cfg) =>
{
    var offlineCutoff = DateTime.UtcNow.AddSeconds(-cfg.GetValue("Scheduler:WorkerOfflineSeconds", 90));
    var result = new
    {
        exportStats = await db.Exports.AsNoTracking()
            .GroupBy(x => new { x.ProjectId, x.Status })
            .Select(g => new { projectId = g.Key.ProjectId, status = g.Key.Status, count = g.Count() }).ToListAsync(),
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

api.MapGet("/api/v1/audit", async (AppDbContext db) => Results.Ok(await db.AuditEvents.AsNoTracking().OrderByDescending(x => x.Id).Take(200).ToListAsync()));
app.Run();

static void ApplyProject(Project p, ProjectUpsertRequest r)
{
    p.Code = r.Code.Trim(); p.Name = r.Name.Trim(); p.Active = r.Active;
    p.OutputRoot = r.OutputRoot.Trim(); p.FolderTemplate = r.FolderTemplate; p.FileNameTemplate = r.FileNameTemplate;
    p.IndexSourceType = r.IndexSourceType; p.IndexConnectionKey = r.IndexConnectionKey; p.IndexQuery = r.IndexQuery;
    p.OcrMode = r.OcrMode.ToUpperInvariant(); p.OcrLanguage = r.OcrLanguage; p.AutoRotate = r.AutoRotate; p.Deskew = r.Deskew; p.Clean = r.Clean;
    p.CompressionEnabled = r.CompressionEnabled; p.CompressionProfile = r.CompressionProfile;
    p.PdfAProfile = r.PdfAProfile.ToUpperInvariant();
    if (p.PdfAProfile is not ("NONE" or "PDF/A-1B" or "PDF/A-2B" or "PDF/A-2U" or "PDF/A-3B"))
        throw new InvalidOperationException("Perfil PDF/A no soportado. Valores válidos: NONE, PDF/A-1B, PDF/A-2B, PDF/A-2U, PDF/A-3B.");
    p.RequirePdfAValidation = p.PdfAProfile != "NONE";
    p.EmbedMetadata = r.EmbedMetadata; p.EmbedXmp = r.EmbedXmp; p.MetadataMapJson = string.IsNullOrWhiteSpace(r.MetadataMapJson) ? "{}" : r.MetadataMapJson;
    p.DeliveryProfileJson = string.IsNullOrWhiteSpace(r.DeliveryProfileJson) ? "{}" : r.DeliveryProfileJson;
    p.IndexProfileJson = string.IsNullOrWhiteSpace(r.IndexProfileJson) ? "{}" : r.IndexProfileJson;
    p.MinCpuFreePercent = Math.Clamp(r.MinCpuFreePercent, 0, 100); p.MinRamFreePercent = Math.Clamp(r.MinRamFreePercent, 0, 100);
    p.MaxWorkers = Math.Max(1, r.MaxWorkers); p.MaxConcurrentJobsPerWorker = Math.Max(1, r.MaxConcurrentJobsPerWorker); p.AllowApiOverrides = r.AllowApiOverrides;
}

static async Task<string?> ValidateManifestAsync(string manifestPath, string root, CancellationToken ct)
{
    try
    {
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(manifestPath, ct));
        if (!document.RootElement.TryGetProperty("files", out var files) || files.ValueKind != JsonValueKind.Array) return "El manifiesto no contiene files[].";
        foreach (var entry in files.EnumerateArray())
        {
            var relative = entry.GetProperty("path").GetString();
            var expected = entry.GetProperty("sha256").GetString();
            if (string.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative) || relative.Contains("..", StringComparison.Ordinal)) return "Ruta insegura en el manifiesto.";
            var path = Path.GetFullPath(Path.Combine(root, relative));
            var rootFull = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!path.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase) || !File.Exists(path)) return $"No existe el artefacto manifestado: {relative}.";
            await using var stream = File.OpenRead(path);
            var actual = Convert.ToHexString(await SHA256.HashDataAsync(stream, ct));
            if (!actual.Equals(expected, StringComparison.OrdinalIgnoreCase)) return $"SHA-256 no coincide para {relative}.";
        }
        return null;
    }
    catch (Exception ex) { return ex.Message; }
}
