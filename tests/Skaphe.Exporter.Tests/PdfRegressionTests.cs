using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using PdfSharp.Pdf.IO;
using Skaphe.Exporter.Worker;
using Xunit;

namespace Skaphe.Exporter.Tests;

public sealed class PdfRegressionTests
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "skaphe-regression", Guid.NewGuid().ToString("N"));
    private static LeaseResponse Job(int start = 1, int end = 2)
    {
        var id = Guid.NewGuid();
        return new(id, Guid.NewGuid(), "batch", Path.Combine(AppContext.BaseDirectory, "sample.pdf"), "doc", start, end,
            JsonSerializer.SerializeToElement(new
            {
                EXPEDIENTE = "EXP-100",
                RADICADO = "RAD-001",
                pdfMetadata = new
                {
                    native = new { title = "RAD-001" },
                    additional = new { Expediente = "EXP-100" }
                }
            }),
            new(Guid.NewGuid(), "TEST", Path.Combine(Root, id.ToString()), Path.Combine(Root, id.ToString()), "", "", "{EXPEDIENTE}", "{RADICADO}.pdf", "DISABLED", "spa", false, false, false, false, "ebook", "NONE", false, true, false, "{\"RADICADO\":\"Title\",\"EXPEDIENTE\":\"Expediente\"}"), Guid.NewGuid());
    }
    private static PdfProcessor Processor() => new(new ConfigurationBuilder().Build(), new(), new ExternalPdfService(new HttpClient(), new ConfigurationBuilder().Build(), NullLogger<ExternalPdfService>.Instance), new PackageBuilder(new ConfigurationBuilder().Build(), new(), NullLogger<PackageBuilder>.Instance), NullLogger<PdfProcessor>.Instance);

    [Theory]
    [InlineData(1, 1)] [InlineData(1, 2)] [InlineData(3, 4)] [InlineData(5, 6)]
    public async Task SplitPreservesPagesMetadataAndHash(int start, int end)
    {
        var result = await Processor().ProcessAsync(Job(start, end), Root, default);
        using var pdf = PdfReader.Open(result.OutputPath, PdfDocumentOpenMode.Import);
        Assert.Equal(end - start + 1, pdf.PageCount);
        Assert.Equal("RAD-001", pdf.Info.Title);
        Assert.Equal("EXP-100", pdf.Info.Elements.GetString("/SkapheExpediente"));
        Assert.Equal(Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(result.OutputPath))), result.Sha256);
        Assert.Equal(new FileInfo(result.OutputPath).Length, result.OutputBytes);
    }

    [Fact]
    public async Task RetryFromAnotherWorkerReusesBytesAndRecoversUnpublishedOutput()
    {
        var job = Job();
        var first = await Processor().ProcessAsync(job, Path.Combine(Root, "worker1"), default);
        var modified = File.GetLastWriteTimeUtc(first.OutputPath);
        var second = await Processor().ProcessAsync(job with { LeaseToken = Guid.NewGuid() }, Path.Combine(Root, "worker2"), default);
        Assert.Equal(first, second);
        Assert.Equal(modified, File.GetLastWriteTimeUtc(first.OutputPath));
        // Simulate a crash after receipt publication but before the final rename.
        File.Move(first.OutputPath, first.OutputPath + "." + job.JobId.ToString("N") + ".ready");
        Assert.Equal(first, await Processor().ProcessAsync(job with { LeaseToken = Guid.NewGuid() }, Root, default));
        await Assert.ThrowsAsync<IOException>(() => Processor().ProcessAsync(job with { PageEnd = 3 }, Root, default));
        await File.AppendAllTextAsync(first.OutputPath, "tampered");
        await Assert.ThrowsAsync<IOException>(() => Processor().ProcessAsync(job, Root, default));
    }

    [Theory]
    [InlineData(0, 2)] [InlineData(1, 7)] [InlineData(4, 2)]
    public async Task RejectInvalidRanges(int start, int end) =>
        await Assert.ThrowsAsync<InvalidOperationException>(() => Processor().ProcessAsync(Job(start, end), Root, default));

    [Theory]
    [InlineData("NON-COMPLIANT", false)]
    [InlineData("PASS", false)]
    [InlineData("<report><validationReport isCompliant='false'/></report>", false)]
    [InlineData("<report><validationReport isCompliant='true'/></report>", false)]
    [InlineData("<report><validationReport isCompliant='true'/><batchSummary totalJobs='1' failedToParse='0' encrypted='0' outOfMemory='0' veraExceptions='0'><validationReports compliant='1' nonCompliant='0' failedJobs='0'/></batchSummary></report>", true)]
    [InlineData("<report><validationReport isCompliant='true'/><batchSummary totalJobs='1' failedToParse='1' encrypted='0' outOfMemory='0' veraExceptions='0'/></report>", false)]
    [InlineData("<!DOCTYPE r [<!ENTITY e SYSTEM 'file:///secret'>]><report>&e;</report>", false)]
    public void RequireStructuredPositiveValidation(string report, bool expected) => Assert.Equal(expected, VeraPdfReport.IsCompliant(report));
}
