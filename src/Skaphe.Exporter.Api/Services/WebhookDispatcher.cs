using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Channels;

namespace Skaphe.Exporter.Api.Services;

public sealed record WebhookEvent(Guid EventId, Guid ExportId, string BatchId, string Status, int TotalJobs, int CompletedJobs, int FailedJobs, DateTime RequestedAtUtc, DateTime? StartedAtUtc, DateTime? CompletedAtUtc, string? ErrorMessage, string? CallbackUrl, string? CallbackSecret, string? RecordKey = null, string? IndexAiStatus = null);

public sealed class WebhookDispatcher(IHttpClientFactory clients, IConfiguration cfg, ILogger<WebhookDispatcher> log) : BackgroundService
{
    private readonly Channel<WebhookEvent> _queue = Channel.CreateUnbounded<WebhookEvent>();
    public ValueTask EnqueueAsync(WebhookEvent item) => _queue.Writer.WriteAsync(item);
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var item in _queue.Reader.ReadAllAsync(stoppingToken))
        {
            if (!cfg.GetValue("Webhook:Enabled", true)) continue;
            var max = Math.Max(1, cfg.GetValue("Webhook:MaxAttempts", 5));
            var delay = Math.Max(1, cfg.GetValue("Webhook:RetryDelaySeconds", 5));
            for (var attempt = 1; attempt <= max && !stoppingToken.IsCancellationRequested; attempt++)
            {
                try
                {
                    using var request = new HttpRequestMessage(HttpMethod.Post, item.CallbackUrl) { Content = JsonContent.Create(item with { CallbackUrl = null, CallbackSecret = null }) };
                    var body = await request.Content.ReadAsStringAsync(stoppingToken);
                    if (!string.IsNullOrWhiteSpace(item.CallbackSecret))
                    {
                        request.Headers.TryAddWithoutValidation("X-Webhook-Key", item.CallbackSecret);
                        var signature = Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(item.CallbackSecret), Encoding.UTF8.GetBytes(body))).ToLowerInvariant();
                        request.Headers.TryAddWithoutValidation("X-Webhook-Signature", "sha256=" + signature);
                    }
                    using var response = await clients.CreateClient("webhook").SendAsync(request, stoppingToken);
                    if ((int)response.StatusCode is >= 200 and < 300) break;
                    if (attempt == max) log.LogWarning("Webhook {EventId} agotó reintentos con HTTP {StatusCode}.", item.EventId, (int)response.StatusCode);
                }
                catch (Exception ex) when (attempt < max) { log.LogWarning(ex, "Webhook {EventId} falló; reintento {Attempt}.", item.EventId, attempt + 1); }
                if (attempt < max) await Task.Delay(TimeSpan.FromSeconds(delay * attempt), stoppingToken);
            }
        }
    }
}
