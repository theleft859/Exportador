using System.Net;
using System.Net.Http.Json;

namespace Skaphe.Exporter.Worker;

public sealed class ExporterApiClient(HttpClient http, IConfiguration cfg)
{
    private readonly string _base = (cfg["Api:BaseUrl"] ?? "http://localhost:5080").TrimEnd('/');
    private readonly string _key = cfg["Api:WorkerKey"] ?? "";

    private HttpRequestMessage Request(HttpMethod method, string path, HttpContent? content = null)
    {
        var req = new HttpRequestMessage(method, _base + path) { Content = content };
        req.Headers.Add("X-Worker-Key", _key);
        return req;
    }

    public async Task RegisterAsync(WorkerRegisterRequest body, CancellationToken ct)
    {
        using var req = Request(HttpMethod.Post, "/api/v1/workers/register", JsonContent.Create(body));
        using var res = await http.SendAsync(req, ct);
        res.EnsureSuccessStatusCode();
    }

    public async Task HeartbeatAsync(WorkerHeartbeatRequest body, CancellationToken ct)
    {
        using var req = Request(HttpMethod.Post, "/api/v1/workers/heartbeat", JsonContent.Create(body));
        using var res = await http.SendAsync(req, ct);
        res.EnsureSuccessStatusCode();
    }

    public async Task<LeaseResponse?> LeaseAsync(WorkerLeaseRequest body, CancellationToken ct)
    {
        using var req = Request(HttpMethod.Post, "/api/v1/workers/lease", JsonContent.Create(body));
        using var res = await http.SendAsync(req, ct);
        if (res.StatusCode == HttpStatusCode.NoContent) return null;
        res.EnsureSuccessStatusCode();
        return await res.Content.ReadFromJsonAsync<LeaseResponse>(cancellationToken: ct);
    }

    public async Task RenewAsync(Guid jobId, string agentId, Guid leaseToken, CancellationToken ct)
    {
        using var req = Request(HttpMethod.Post, $"/api/v1/workers/jobs/{jobId}/renew", JsonContent.Create(new RenewJobRequest(agentId, leaseToken)));
        using var res = await http.SendAsync(req, ct);
        res.EnsureSuccessStatusCode();
    }

    public async Task CompleteAsync(Guid jobId, CompleteJobRequest body, CancellationToken ct)
    {
        using var req = Request(HttpMethod.Post, $"/api/v1/workers/jobs/{jobId}/complete", JsonContent.Create(body));
        using var res = await http.SendAsync(req, ct);
        if (!res.IsSuccessStatusCode)
        {
            var detail = await res.Content.ReadAsStringAsync(ct);
            throw new HttpRequestException($"La API rechazó la finalización ({(int)res.StatusCode}): {detail}");
        }
    }

    public async Task FailAsync(Guid jobId, FailJobRequest body, CancellationToken ct)
    {
        using var req = Request(HttpMethod.Post, $"/api/v1/workers/jobs/{jobId}/fail", JsonContent.Create(body));
        using var res = await http.SendAsync(req, ct);
        res.EnsureSuccessStatusCode();
    }
}
