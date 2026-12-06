namespace Skaphe.Exporter.Worker;

public sealed class WorkerService(
    ExporterApiClient api,
    ResourceMonitor resources,
    PdfProcessor processor,
    OcrIndexer indexer,
    IConfiguration cfg,
    ILogger<WorkerService> log) : BackgroundService
{
    private string _agentId = "";
    private string _dataDirectory = "";
    private readonly string _hostname = Environment.MachineName;
    private string Version => cfg["Agent:Version"] ?? "0.1.0-mvp";
    private string Platform => cfg["Agent:Platform"] ?? (OperatingSystem.IsWindows() ? "Windows" : "Linux");
    private readonly List<(LeaseResponse Job, Task Task, CancellationTokenSource Cancellation)> _activeJobs = [];
    private string? _lastError;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _dataDirectory = ResolveDataDirectory();
        Directory.CreateDirectory(_dataDirectory);
        _agentId = cfg["Agent:Id"] ?? LoadOrCreateAgentId();

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await EnsureRegistered(stoppingToken);
                break;
            }
            catch (Exception ex)
            {
                log.LogError(ex, "No fue posible registrar el Worker; se reintentará.");
                await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken);
            }
        }

        var heartbeatSeconds = Math.Max(5, cfg.GetValue("Agent:HeartbeatSeconds", 10));
        var idlePollSeconds = Math.Max(2, cfg.GetValue("Agent:IdlePollSeconds", 5));
        var maxConcurrentJobs = Math.Clamp(cfg.GetValue("Agent:MaxConcurrentJobs", 3), 1, 64);
        var lastHeartbeat = DateTime.MinValue;
        var lastLeaseTry = DateTime.MinValue;

        while (!stoppingToken.IsCancellationRequested)
        {
            var snapshot = resources.Read();
            for (var i = _activeJobs.Count - 1; i >= 0; i--)
            {
                if (!_activeJobs[i].Task.IsCompleted) continue;
                try { await _activeJobs[i].Task; } catch { /* error already reported inside ProcessActiveJob */ }
                _activeJobs[i].Cancellation.Dispose();
                _activeJobs.RemoveAt(i);
            }

            if ((DateTime.UtcNow - lastHeartbeat).TotalSeconds >= heartbeatSeconds)
            {
                var state = _activeJobs.Count > 0 ? "BUSY" : "AVAILABLE";
                try
                {
                    await api.HeartbeatAsync(new WorkerHeartbeatRequest(_agentId, _hostname, Version, snapshot.CpuFreePercent, snapshot.RamFreePercent, _activeJobs.Count, state, _lastError, Platform), stoppingToken);
                    foreach (var active in _activeJobs.ToArray())
                        await api.RenewAsync(active.Job.JobId, _agentId, active.Job.LeaseToken, stoppingToken);
                    lastHeartbeat = DateTime.UtcNow;
                }
                catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.Conflict)
                { foreach (var active in _activeJobs) active.Cancellation.Cancel(); log.LogWarning("Lease perdido: se cancela el procesamiento activo."); }
                catch (Exception ex) { log.LogWarning(ex, "Heartbeat/renew falló"); }
            }

            if (_activeJobs.Count < maxConcurrentJobs && (DateTime.UtcNow - lastLeaseTry).TotalSeconds >= idlePollSeconds)
            {
                lastLeaseTry = DateTime.UtcNow;
                try
                {
                    var job = await api.LeaseAsync(new WorkerLeaseRequest(_agentId, snapshot.CpuFreePercent, snapshot.RamFreePercent, Platform), stoppingToken);
                    if (job is not null)
                    {
                        var cancellation = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                        _activeJobs.Add((job, ProcessActiveJob(job, cancellation.Token), cancellation));
                        // Fill the configured slots without waiting for the next poll.
                        lastLeaseTry = DateTime.MinValue;
                    }
                }
                catch (Exception ex)
                {
                    _lastError = ex.Message;
                    log.LogWarning(ex, "No fue posible solicitar trabajo");
                }
            }

            await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
        }
    }

    private async Task ProcessActiveJob(LeaseResponse job, CancellationToken serviceToken)
    {
        try
        {
            log.LogInformation("Procesando Job {JobId} registro {Record} páginas {Start}-{End}", job.JobId, job.RecordKey, job.PageStart, job.PageEnd);
            var result = await processor.ProcessAsync(job, _dataDirectory, serviceToken);
            await indexer.IndexAsync(job, result.OutputPath, serviceToken);
            await api.CompleteAsync(job.JobId, new CompleteJobRequest(_agentId, result.OutputPath, result.Sha256, result.OutputBytes, job.LeaseToken), serviceToken);
            _lastError = null;
            log.LogInformation("Job {JobId} completado: {Output}", job.JobId, result.OutputPath);
        }
        catch (OperationCanceledException) when (serviceToken.IsCancellationRequested) { }
        catch (Exception ex)
        {
            _lastError = ex.Message;
            log.LogError(ex, "Job {JobId} falló", job.JobId);
            try { await api.FailAsync(job.JobId, new FailJobRequest(_agentId, ex.ToString(), true, job.LeaseToken), CancellationToken.None); }
            catch (Exception reportEx) { log.LogError(reportEx, "No fue posible reportar fallo de Job {JobId}", job.JobId); }
        }
    }

    private async Task EnsureRegistered(CancellationToken ct) =>
        await api.RegisterAsync(new WorkerRegisterRequest(_agentId, _hostname, Version, Platform), ct);

    private string ResolveDataDirectory()
    {
        var configured = cfg["Agent:DataDirectory"];
        if (!string.IsNullOrWhiteSpace(configured)) return configured;
        if (OperatingSystem.IsWindows())
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Skaphe", "DocumentExporter", "Worker");
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Skaphe", "DocumentExporter", "Worker");
    }

    private string LoadOrCreateAgentId()
    {
        var path = Path.Combine(_dataDirectory, "agent-id.txt");
        if (File.Exists(path)) return File.ReadAllText(path).Trim();
        var id = $"{_hostname}-{Guid.NewGuid():N}";
        File.WriteAllText(path, id);
        return id;
    }
}
