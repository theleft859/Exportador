using System.Text.Json;

namespace Skaphe.Exporter.Worker;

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

public sealed record ResourceSnapshot(double CpuFreePercent, double RamFreePercent);
public sealed record ProcessResult(string OutputPath, string Sha256, long OutputBytes);
public sealed record OcrPageDocument(string Id, string ProjectId, string ProjectCode, string ExportId, string JobId, string BatchId, string RecordKey, int PageNumber, string Text, string PdfPath, string CreatedAt);
