using System.Text.Json;
using Skaphe.Exporter.Api.Contracts;
using Skaphe.Exporter.Api.Services;
using Xunit;

public class InlineDivisionTests
{
    private static CreateExportRequest Request(params ExportDivisionRequest[] divisions) => new(Guid.NewGuid(), "batch", @"D:\input.pdf", null, divisions.ToList());
    private static ExportDivisionRequest Division(string key, int end = 2) => new(key, 1, end, JsonSerializer.SerializeToElement(new { }));
    [Fact] public void AcceptsInlineDivisions() => Assert.Null(InputValidation.Validate(Request(Division("A"), Division("B"))));
    [Fact] public void RejectsEmptyArray() => Assert.NotNull(InputValidation.Validate(Request()));
    [Fact] public void RejectsDuplicateNames() => Assert.NotNull(InputValidation.Validate(Request(Division("A"), Division("a"))));
    [Fact] public void RejectsInvalidPages() => Assert.NotNull(InputValidation.Validate(Request(Division("A", 0))));
    [Fact] public void RequiresPdfMetadata() => Assert.NotNull(InputValidation.ValidatePdfMetadata(JsonSerializer.SerializeToElement(new {})));
    [Fact] public void AcceptsNativeAndAdditional() => Assert.Null(InputValidation.ValidatePdfMetadata(JsonSerializer.SerializeToElement(new { pdfMetadata = new { native = new { title = "Documento", keywords = new[] { "Uno" } }, additional = new { Expediente = "1" } } })));
}
