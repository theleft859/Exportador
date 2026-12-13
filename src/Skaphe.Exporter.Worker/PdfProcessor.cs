using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace Skaphe.Exporter.Worker;

public sealed class PdfProcessor(IConfiguration cfg, ProcessRunner runner, ExternalPdfService external, PackageBuilder packages, ILogger<PdfProcessor> log)
{
    public async Task<ProcessResult> ProcessAsync(LeaseResponse job, string dataDirectory, CancellationToken ct)
    {
        var sourcePath = PathMapper.Translate(job.SourcePdfPath, job.Project.SourceWindowsRoot, job.Project.SourceLinuxRoot, cfg);
        var stagingRoot = PathMapper.Translate(job.Project.StagingRoot, cfg);
        var replaceOriginal = IsReplaceOriginal(job.Project.DeliveryProfileJson);
        if (!File.Exists(sourcePath)) throw new FileNotFoundException("No existe el PDF origen o el Worker no tiene acceso.", sourcePath);
        var destination = replaceOriginal ? sourcePath : TemplateRenderer.BuildOutputPath(job, stagingRoot);
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        using var destinationLock = new FileStream(destination + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        var recipe = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
        { job.JobId, job.ExportId, job.PageStart, job.PageEnd, job.RecordKey, job.BatchId, job.Metadata, job.Project, SourceHash = await Sha256Async(sourcePath, ct) }))));
        var receiptPath = destination + ".receipt.json";
        var ready = destination + "." + job.JobId.ToString("N") + ".ready";
        if (File.Exists(receiptPath))
        {
            var receipt = JsonSerializer.Deserialize<Receipt>(await File.ReadAllTextAsync(receiptPath, ct)) ?? throw new IOException("Recibo inválido.");
            if (receipt.Recipe != recipe)
            {
                if (!replaceOriginal) throw new IOException("Destino reservado por una exportación o entrada diferente.");
                // A replacement job owns the original path; an old receipt must not
                // prevent a later explicit OCR replacement from being retried.
                File.Delete(receiptPath);
            }
            else
            {
                var saved = File.Exists(destination) ? destination : ready;
                if (!File.Exists(saved) || await Sha256Async(saved, ct) != receipt.Sha256) throw new IOException("El resultado persistido no coincide con el recibo.");
                if (saved != destination) File.Move(ready, destination, replaceOriginal);
                return new ProcessResult(destination, receipt.Sha256, new FileInfo(destination).Length);
            }
        }
        if (File.Exists(destination) && !replaceOriginal) throw new IOException("Destino existente sin recibo verificable; no se sobrescribe.");
        var work = Path.Combine(dataDirectory, "jobs", job.JobId.ToString("N"), job.LeaseToken.ToString("N"));
        Directory.CreateDirectory(work);

        var current = Path.Combine(work, "01-split.pdf");
        Split(sourcePath, current, job.PageStart, job.PageEnd);

        if (!job.Project.OcrMode.Equals("DISABLED", StringComparison.OrdinalIgnoreCase))
            current = await NormalizeForOcrAsync(current, work, ct);

        if (!job.Project.OcrMode.Equals("DISABLED", StringComparison.OrdinalIgnoreCase))
            current = await RunOcrAsync(current, work, job.Project, ct);

        if (job.Project.CompressionEnabled)
            current = await CompressAsync(current, work, job.Project.CompressionProfile, ct);

        if (job.Project.EmbedMetadata)
            current = WritePdfMetadata(current, work, job);

        if (job.Project.EmbedXmp)
            current = await WriteXmpAsync(current, work, job, ct);

        if (!job.Project.PdfAProfile.Equals("NONE", StringComparison.OrdinalIgnoreCase))
        {
            current = await ConvertPdfAAsync(current, work, job.Project.PdfAProfile, ct);
            current = await ApplyPdfAIdentificationAsync(current, work, job.Project.PdfAProfile, ct);
            // A selected archival profile must be verified on the final converted file.
            await ValidatePdfAAsync(current, job.Project.PdfAProfile, ct);
        }

        // La firma/estampado externo siempre ocurre después de PDF/A y su validación.
        current = await external.ApplyAsync(current, work, job, ct);
        if (!job.Project.PdfAProfile.Equals("NONE", StringComparison.OrdinalIgnoreCase))
            await ValidatePdfAAsync(current, job.Project.PdfAProfile, ct);

        var hash = await Sha256Async(current, ct);
        var packageFiles = await packages.BuildAsync(current, destination, job, work, hash, ct);
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);

        ct.ThrowIfCancellationRequested();
        if (File.Exists(destination) && !replaceOriginal) throw new IOException("El destino apareció durante el procesamiento; no se sobrescribe.");

        // Persist bytes and receipt before exposing the final PDF. A retry on another
        // machine can recover the same bytes without running the pipeline again.
        File.Copy(current, ready, true);
        foreach (var packageFile in packageFiles)
            File.Copy(packageFile, Path.Combine(Path.GetDirectoryName(ready)!, Path.GetFileName(packageFile)), true);
        using (var durable = new FileStream(ready, FileMode.Open, FileAccess.Write, FileShare.None)) durable.Flush(true);
        var receiptTemp = receiptPath + ".tmp";
        await File.WriteAllTextAsync(receiptTemp, JsonSerializer.Serialize(new Receipt(recipe, hash)), ct);
        using (var durable = new FileStream(receiptTemp, FileMode.Open, FileAccess.Write, FileShare.None)) durable.Flush(true);
        File.Move(receiptTemp, receiptPath, true);
        // En modo reemplazo el original solo se toca después de OCR y validaciones exitosas.
        File.Move(ready, destination, replaceOriginal);
        try
        {
            File.SetAttributes(receiptPath, File.GetAttributes(receiptPath) | FileAttributes.Hidden);
            File.SetAttributes(destination + ".lock", File.GetAttributes(destination + ".lock") | FileAttributes.Hidden);
        }
        catch (Exception ex) { log.LogDebug(ex, "No fue posible ocultar archivos auxiliares de {Destination}", destination); }
        try { Directory.Delete(work, true); } catch (Exception ex) { log.LogWarning(ex, "No fue posible borrar temporal {Work}", work); }
        return new ProcessResult(destination, hash, new FileInfo(destination).Length);
    }

    private sealed record Receipt(string Recipe, string Sha256);

    private static bool IsReplaceOriginal(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json ?? "{}");
            return doc.RootElement.TryGetProperty("replaceOriginal", out var value) && value.ValueKind == JsonValueKind.True;
        }
        catch { return false; }
    }

    private static void Split(string source, string output, int pageStart, int pageEnd)
    {
        using var input = PdfReader.Open(source, PdfDocumentOpenMode.Import);
        // Direct OCR jobs use Int32.MaxValue as an explicit whole-document marker.
        if (pageEnd == int.MaxValue) pageEnd = input.PageCount;
        if (pageStart < 1 || pageEnd > input.PageCount || pageEnd < pageStart)
            throw new InvalidOperationException($"Rango {pageStart}-{pageEnd} inválido para PDF de {input.PageCount} páginas.");
        using var doc = new PdfDocument();
        for (var i = pageStart - 1; i <= pageEnd - 1; i++) doc.AddPage(input.Pages[i]);
        doc.Save(output);
    }

    private async Task<string> NormalizeForOcrAsync(string input, string work, CancellationToken ct)
    {
        var output = Path.Combine(work, "01-normalized.pdf");
        var args = new[]
        {
            "-sDEVICE=pdfwrite",
            "-dBATCH",
            "-dNOPAUSE",
            "-dSAFER",
            $"-sOutputFile={output}",
            input
        };
        var r = await runner.RunAsync(cfg["Tools:Ghostscript"] ?? "gswin64c.exe", args, ct);
        if (r.ExitCode != 0 || !File.Exists(output))
            throw new InvalidOperationException($"Ghostscript no pudo normalizar el PDF para OCR ({r.ExitCode}): {r.Stderr}\n{r.Stdout}");
        return output;
    }

    private async Task<string> RunOcrAsync(string input, string work, EffectiveProjectOptions p, CancellationToken ct)
    {
        var output = Path.Combine(work, "02-ocr.pdf");
        var args = new List<string> { "--output-type", "pdf", "-l", p.OcrLanguage };
        if (p.OcrMode.Equals("ALWAYS", StringComparison.OrdinalIgnoreCase)) args.Add("--force-ocr"); else args.Add("--skip-text");
        if (p.AutoRotate) args.Add("--rotate-pages");
        if (p.Deskew) args.Add("--deskew");
        if (p.Clean) args.Add("--clean");
        args.Add(input); args.Add(output);
        var r = await runner.RunAsync(cfg["Tools:OcrMyPdf"] ?? "ocrmypdf", args, ct);
        if (r.ExitCode != 0) throw new InvalidOperationException($"OCRmyPDF falló ({r.ExitCode}): {r.Stderr}\n{r.Stdout}");
        return output;
    }

    private async Task<string> CompressAsync(string input, string work, string profile, CancellationToken ct)
    {
        var output = Path.Combine(work, "03-compressed.pdf");
        var normalized = profile.ToLowerInvariant() is "screen" or "ebook" or "printer" or "prepress" ? profile.ToLowerInvariant() : "ebook";
        var args = new[] { "-dBATCH", "-dNOPAUSE", "-sDEVICE=pdfwrite", $"-dPDFSETTINGS=/{normalized}", $"-sOutputFile={output}", input };
        var r = await runner.RunAsync(cfg["Tools:Ghostscript"] ?? "gswin64c.exe", args, ct);
        if (r.ExitCode != 0) throw new InvalidOperationException($"Ghostscript compresión falló ({r.ExitCode}): {r.Stderr}");
        return output;
    }

    private static string WritePdfMetadata(string input, string work, LeaseResponse job)
    {
        var output = Path.Combine(work, "04-metadata.pdf");
        using var doc = PdfReader.Open(input, PdfDocumentOpenMode.Modify);
        var vars = TemplateRenderer.ToVariables(job);
        Dictionary<string, string> map;
        try { map = JsonSerializer.Deserialize<Dictionary<string, string>>(job.Project.MetadataMapJson) ?? new(); }
        catch { map = new(); }

        if (!job.Metadata.TryGetProperty("pdfMetadata", out var pdfMetadata) || pdfMetadata.ValueKind != JsonValueKind.Object || !pdfMetadata.TryGetProperty("native", out var native) || native.ValueKind != JsonValueKind.Object || !pdfMetadata.TryGetProperty("additional", out var additional) || additional.ValueKind != JsonValueKind.Object)
            throw new InvalidOperationException("La metadata PDF es obligatoria: incluya pdfMetadata.native y pdfMetadata.additional.");

        if (native.TryGetProperty("title", out var title)) doc.Info.Title = title.GetString() ?? string.Empty;
        if (native.TryGetProperty("author", out var author)) doc.Info.Author = author.GetString() ?? string.Empty;
        if (native.TryGetProperty("subject", out var subject)) doc.Info.Subject = subject.GetString() ?? string.Empty;
        if (native.TryGetProperty("creator", out var creator)) doc.Info.Creator = creator.GetString() ?? string.Empty;
        if (native.TryGetProperty("producer", out var producer)) doc.Info.Elements.SetString("/Producer", producer.GetString() ?? string.Empty);
        if (native.TryGetProperty("keywords", out var keywords)) doc.Info.Keywords = keywords.ValueKind == JsonValueKind.Array ? string.Join(", ", keywords.EnumerateArray().Select(x => x.GetString()).Where(x => !string.IsNullOrWhiteSpace(x))) : keywords.GetString() ?? string.Empty;
        foreach (var item in additional.EnumerateObject())
        {
            var key = new string(item.Name.Where(char.IsLetterOrDigit).ToArray());
            if (key.Length > 0) doc.Info.Elements.SetString("/Skaphe" + key, item.Value.ToString());
        }

        if (map.Count == 0)
        {
            doc.Info.Title = job.RecordKey;
            doc.Info.Elements.SetString("/Producer", "Skaphe Document Exporter");
        }
        foreach (var kv in map)
        {
            if (!vars.TryGetValue(kv.Key, out var value) || string.IsNullOrWhiteSpace(value)) continue;
            switch (kv.Value.ToLowerInvariant())
            {
                case "title": doc.Info.Title = value; break;
                case "author": doc.Info.Author = value; break;
                case "subject": doc.Info.Subject = value; break;
                case "keywords": doc.Info.Keywords = value; break;
                case "creator": doc.Info.Creator = value; break;
                case "producer": doc.Info.Elements.SetString("/Producer", value); break;
                default:
                    var key = new string(kv.Value.Where(char.IsLetterOrDigit).ToArray());
                    if (key.Length > 0) doc.Info.Elements.SetString("/Skaphe" + key, value);
                    break;
            }
        }
        if (string.IsNullOrWhiteSpace(doc.Info.Producer))
            doc.Info.Elements.SetString("/Producer", "Skaphe Document Exporter");
        doc.Save(output);
        return output;
    }

    private async Task<string> WriteXmpAsync(string input, string work, LeaseResponse job, CancellationToken ct)
    {
        var output = Path.Combine(work, "05-xmp.pdf");
        File.Copy(input, output, true);
        var vars = TemplateRenderer.ToVariables(job);
        Dictionary<string, string> map;
        try { map = JsonSerializer.Deserialize<Dictionary<string, string>>(job.Project.MetadataMapJson) ?? new(); }
        catch { map = new(); }

        var args = new List<string> { "-overwrite_original" };
        foreach (var kv in map)
        {
            if (!vars.TryGetValue(kv.Key, out var value) || string.IsNullOrWhiteSpace(value)) continue;
            var tag = kv.Value.ToLowerInvariant() switch
            {
                "title" => "XMP-dc:Title",
                "author" => "XMP-dc:Creator",
                "subject" => "XMP-dc:Description",
                "keywords" => "XMP-pdf:Keywords",
                "creator" => "XMP-xmp:CreatorTool",
                "producer" => "XMP-pdf:Producer",
                _ => null
            };
            if (tag is not null) args.Add($"-{tag}={value}");
        }
        args.Add(output);
        var r = await runner.RunAsync(cfg["Tools:ExifTool"] ?? "exiftool.exe", args, ct);
        if (r.ExitCode != 0) throw new InvalidOperationException($"ExifTool XMP falló ({r.ExitCode}): {r.Stderr}");
        return output;
    }

    private async Task<string> ConvertPdfAAsync(string input, string work, string profile, CancellationToken ct)
    {
        var level = profile.ToUpperInvariant() switch { "PDF/A-1B" => "1", "PDF/A-2B" or "PDF/A-2U" => "2", "PDF/A-3B" => "3", _ => throw new InvalidOperationException($"Perfil PDF/A no soportado: {profile}") };
        var def = cfg["Tools:PdfADefinitionFile"];
        if (string.IsNullOrWhiteSpace(def) || !File.Exists(def))
            throw new InvalidOperationException("PDF/A está habilitado pero Tools:PdfADefinitionFile no apunta a un pdfa_def.ps válido con OutputIntent/ICC.");
        var output = Path.Combine(work, "06-pdfa.pdf");
        var args = new[]
        {
            $"-dPDFA={level}", "-dBATCH", "-dNOPAUSE", "-dNOOUTERSAVE", "-sDEVICE=pdfwrite",
            "-sProcessColorModel=DeviceRGB", "-sColorConversionStrategy=RGB", "-dPDFACompatibilityPolicy=1",
            $"-sOutputFile={output}", def, input
        };
        var r = await runner.RunAsync(cfg["Tools:Ghostscript"] ?? "gswin64c.exe", args, ct);
        if (r.ExitCode != 0) throw new InvalidOperationException($"Conversión PDF/A falló ({r.ExitCode}): {r.Stderr}\n{r.Stdout}");
        return output;
    }

    private async Task<string> ApplyPdfAIdentificationAsync(string input, string work, string profile, CancellationToken ct)
    {
        if (!profile.Equals("PDF/A-2U", StringComparison.OrdinalIgnoreCase)) return input;
        var output = Path.Combine(work, "06-pdfa-identified.pdf");
        File.Copy(input, output, true);
        var args = new[]
        {
            "-overwrite_original",
            "-XMP-pdfaid:Part=2",
            "-XMP-pdfaid:Conformance=U",
            output
        };
        var r = await runner.RunAsync(cfg["Tools:ExifTool"] ?? "exiftool.exe", args, ct);
        if (r.ExitCode != 0 || !File.Exists(output) || !await ContainsPdfAConformanceUAsync(output, ct))
        {
            if (!PatchPdfAConformance(output))
                throw new InvalidOperationException($"No fue posible establecer la identificación XMP PDF/A-2U ({r.ExitCode}): {r.Stderr}\n{r.Stdout}");
        }
        return output;
    }

    private static async Task<bool> ContainsPdfAConformanceUAsync(string path, CancellationToken ct)
    {
        var bytes = await File.ReadAllBytesAsync(path, ct);
        return Encoding.ASCII.GetString(bytes).Contains("pdfaid:conformance='U'", StringComparison.Ordinal) ||
               Encoding.ASCII.GetString(bytes).Contains("pdfaid:conformance=\"U\"", StringComparison.Ordinal);
    }

    private static bool PatchPdfAConformance(string path)
    {
        var bytes = File.ReadAllBytes(path);
        var changed = ReplaceAscii(bytes, "pdfaid:conformance='B'", "pdfaid:conformance='U'") ||
                      ReplaceAscii(bytes, "pdfaid:conformance=\"B\"", "pdfaid:conformance=\"U\"");
        if (changed) File.WriteAllBytes(path, bytes);
        return changed;
    }

    private static bool ReplaceAscii(byte[] bytes, string oldValue, string newValue)
    {
        var oldBytes = Encoding.ASCII.GetBytes(oldValue);
        var newBytes = Encoding.ASCII.GetBytes(newValue);
        for (var i = 0; i <= bytes.Length - oldBytes.Length; i++)
        {
            if (!bytes.AsSpan(i, oldBytes.Length).SequenceEqual(oldBytes)) continue;
            newBytes.CopyTo(bytes, i);
            return true;
        }
        return false;
    }

    private async Task ValidatePdfAAsync(string input, string profile, CancellationToken ct)
    {
        var flavour = profile.ToUpperInvariant() switch { "PDF/A-1B" => "1b", "PDF/A-2B" => "2b", "PDF/A-2U" => "2u", "PDF/A-3B" => "3b", _ => throw new InvalidOperationException("Perfil PDF/A inválido.") };
        var r = await runner.RunAsync(cfg["Tools:VeraPdf"] ?? "verapdf.bat", new[] { "--format", "xml", "--flavour", flavour, input }, ct);

        if (r.ExitCode != 0 || !VeraPdfReport.IsCompliant(r.Stdout))
            throw new InvalidOperationException($"veraPDF no confirmó conformidad PDF/A. Exit={r.ExitCode}. {r.Stdout} {r.Stderr}");
    }

    private static async Task<string> Sha256Async(string path, CancellationToken ct)
    {
        await using var stream = File.OpenRead(path);
        var hash = await SHA256.HashDataAsync(stream, ct);
        return Convert.ToHexString(hash);
    }
}
