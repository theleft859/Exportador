using System.Net.Http.Json;
using System.Text.Json;

namespace Skaphe.Exporter.Worker;

public sealed class MeilisearchClient(HttpClient http, IConfiguration cfg, ILogger<MeilisearchClient> log)
{
    private readonly string _baseUrl = (cfg["Search:BaseUrl"] ?? "").TrimEnd('/');
    private readonly string _apiKey = cfg["Search:ApiKey"] ?? "";
    private readonly string _index = cfg["Search:Index"] ?? "documentos_ocr";
    private readonly int _maxRetries = Math.Clamp(cfg.GetValue("Search:MaxRetries", 3), 1, 10);

    public bool Enabled => cfg.GetValue("Search:Enabled", false) && Uri.TryCreate(_baseUrl, UriKind.Absolute, out _);

    public async Task IndexAsync(IReadOnlyList<OcrPageDocument> documents, CancellationToken ct)
    {
        if (!Enabled || documents.Count == 0) return;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, $"{_baseUrl}/indexes/{Uri.EscapeDataString(_index)}/documents?primaryKey=id");
                request.Headers.Add("Authorization", $"Bearer {_apiKey}");
                request.Content = JsonContent.Create(documents, options: new JsonSerializerOptions(JsonSerializerDefaults.Web));
                using var response = await http.SendAsync(request, ct);
                if (response.IsSuccessStatusCode) return;
                var body = await response.Content.ReadAsStringAsync(ct);
                throw new HttpRequestException($"Meilisearch respondió {(int)response.StatusCode}: {body}");
            }
            catch (Exception ex) when (attempt < _maxRetries && ex is not OperationCanceledException)
            {
                log.LogWarning(ex, "Reintento {Attempt}/{Max} indexando OCR en Meilisearch", attempt, _maxRetries);
                await Task.Delay(TimeSpan.FromSeconds(Math.Min(30, attempt * 2)), ct);
            }
        }
    }
}
