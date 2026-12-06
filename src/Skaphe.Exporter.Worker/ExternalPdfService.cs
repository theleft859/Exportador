using System.Net.Http.Json;

namespace Skaphe.Exporter.Worker;

/// <summary>Adaptador opcional para proveedores externos de firma o estampado.</summary>
public sealed class ExternalPdfService(HttpClient http, IConfiguration cfg, ILogger<ExternalPdfService> log)
{
    public async Task<string> ApplyAsync(string input, string work, LeaseResponse job, CancellationToken ct)
    {
        if (!cfg.GetValue<bool>("ExternalPdfService:Enabled")) return input;
        var endpoint = cfg["ExternalPdfService:Endpoint"];
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http"))
            throw new InvalidOperationException("ExternalPdfService está habilitado pero Endpoint no es una URL válida.");
        var apiKey = cfg["ExternalPdfService:ApiKey"];
        if (!string.IsNullOrWhiteSpace(apiKey)) http.DefaultRequestHeaders.Authorization = new("Bearer", apiKey);
        using var request = new HttpRequestMessage(HttpMethod.Post, uri);
        var mode = cfg["ExternalPdfService:RequestMode"]?.Trim().ToUpperInvariant() ?? "MULTIPART";
        if (mode == "BASE64")
        {
            var payload = new Dictionary<string, object?>
            {
                [cfg["ExternalPdfService:Base64Field"] ?? "documentBase64"] = Convert.ToBase64String(await File.ReadAllBytesAsync(input, ct)),
                ["recordKey"] = job.RecordKey,
                ["jobId"] = job.JobId.ToString()
            };
            request.Content = JsonContent.Create(payload);
        }
        else if (mode == "MULTIPART")
        {
            using var form = new MultipartFormDataContent();
            await using var stream = File.OpenRead(input);
            using var file = new StreamContent(stream);
            file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/pdf");
            form.Add(file, cfg["ExternalPdfService:FileField"] ?? "file", Path.GetFileName(input));
            form.Add(new StringContent(job.RecordKey), "recordKey");
            form.Add(new StringContent(job.JobId.ToString()), "jobId");
            request.Content = new ByteArrayContent(await form.ReadAsByteArrayAsync(ct));
            request.Content.Headers.ContentType = form.Headers.ContentType;
        }
        else throw new InvalidOperationException("ExternalPdfService:RequestMode debe ser MULTIPART o BASE64.");
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException($"El proveedor externo devolvió {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync(ct)}");
        var output = Path.Combine(work, "07-external-signed.pdf");
        await using var destination = File.Create(output);
        await response.Content.CopyToAsync(destination, ct);
        if (new FileInfo(output).Length == 0) throw new InvalidOperationException("El proveedor externo devolvió un PDF vacío.");
        log.LogInformation("PDF {JobId} procesado por proveedor externo {Endpoint}", job.JobId, uri.Host);
        return output;
    }
}
