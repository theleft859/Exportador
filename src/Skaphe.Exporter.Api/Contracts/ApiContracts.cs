using System.Text.Json;

namespace Skaphe.Exporter.Api.Contracts;

public sealed record ProjectUpsertRequest(
    string Code,
    string Name,
    bool Active,
    string OutputRoot,
    string FolderTemplate,
    string FileNameTemplate,
    string IndexSourceType,
    string IndexConnectionKey,
    string IndexQuery,
    string OcrMode,
    string OcrLanguage,
    bool AutoRotate,
    bool Deskew,
    bool Clean,
    bool CompressionEnabled,
    string CompressionProfile,
    string PdfAProfile,
    bool RequirePdfAValidation,
    bool EmbedMetadata,
    bool EmbedXmp,
    string MetadataMapJson,
    double MinCpuFreePercent,
    double MinRamFreePercent,
    int MaxWorkers,
    int MaxConcurrentJobsPerWorker,
    bool AllowApiOverrides,
    string DeliveryProfileJson = "{}",
    string IndexProfileJson = "{}");

public sealed record IndexRecordRequest(Guid ProjectId, string BatchId, string RecordKey, int PageStart, int PageEnd, JsonElement Metadata);

public sealed record ExportOverrides(string? OcrMode, string? PdfAProfile, bool? EmbedMetadata, bool? EmbedXmp, bool? CompressionEnabled);
public sealed record ExportDivisionRequest(string RecordKey, int PageStart, int PageEnd, JsonElement Metadata);
public sealed record IndexDocumentRequest(JsonElement Data);
public sealed record IndexExportPayload(string BatchId, string SourcePdfPath, List<IndexDocumentRequest> Documents, JsonElement? Context = null);
public sealed record CreateExportRequest(Guid ProjectId, string BatchId, string SourcePdfPath, ExportOverrides? Options, List<ExportDivisionRequest>? Divisions = null, string? CallbackUrl = null, string? CallbackSecret = null, JsonElement? IndexPayload = null);
public sealed record DirectOcrRequest(Guid ProjectId, string OutputRoot, List<string> PdfPaths, string OcrLanguage = "spa", int MaxWorkers = 40, int MaxConcurrentJobsPerWorker = 5, bool ReplaceOriginal = false);

public sealed record WorkerRegisterRequest(string AgentId, string Hostname, string Version, string Platform = "Linux");
public sealed record WorkerHeartbeatRequest(string AgentId, string Hostname, string Version, double CpuFreePercent, double RamFreePercent, int CurrentJobs, string Status, string? LastError, string Platform = "Linux");
public sealed record WorkerLeaseRequest(string AgentId, double CpuFreePercent, double RamFreePercent, string Platform = "Linux");
public sealed record RenewJobRequest(string AgentId, Guid LeaseToken);
public sealed record CompleteJobRequest(string AgentId, string OutputPath, string Sha256, long OutputBytes, Guid LeaseToken);
public sealed record FailJobRequest(string AgentId, string Error, bool Retryable, Guid LeaseToken);

public sealed record EffectiveProjectOptions(
    Guid ProjectId,
    string ProjectCode,
    string OutputRoot,
    string StagingRoot,
    string SourceWindowsRoot,
    string SourceLinuxRoot,
    string FolderTemplate,
    string FileNameTemplate,
    string OcrMode,
    string OcrLanguage,
    bool AutoRotate,
    bool Deskew,
    bool Clean,
    bool CompressionEnabled,
    string CompressionProfile,
    string PdfAProfile,
    bool RequirePdfAValidation,
    bool EmbedMetadata,
    bool EmbedXmp,
    string MetadataMapJson,
    string DeliveryProfileJson = "{}");

public sealed record LeaseResponse(
    Guid JobId,
    Guid ExportId,
    string BatchId,
    string SourcePdfPath,
    string RecordKey,
    int PageStart,
    int PageEnd,
    JsonElement Metadata,
    EffectiveProjectOptions Project, Guid LeaseToken);
