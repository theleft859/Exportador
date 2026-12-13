namespace Skaphe.Exporter.Api.Domain;

public sealed class Project
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public bool Active { get; set; } = true;

    public string OutputRoot { get; set; } = "";
    public Guid? StorageProfileId { get; set; }
    public StorageProfile? StorageProfile { get; set; }
    public string? OutputRelativePath { get; set; }
    public string FolderTemplate { get; set; } = "{BATCH_ID}";
    public string FileNameTemplate { get; set; } = "{RECORD_KEY}.pdf";

    public string IndexSourceType { get; set; } = "Internal";
    public string IndexConnectionKey { get; set; } = "";
    public string IndexQuery { get; set; } = "";

    public string OcrMode { get; set; } = "DISABLED";
    public string OcrLanguage { get; set; } = "spa";
    public bool AutoRotate { get; set; } = true;
    public bool Deskew { get; set; } = true;
    public bool Clean { get; set; } = true;

    public bool CompressionEnabled { get; set; }
    public string CompressionProfile { get; set; } = "ebook";

    public string PdfAProfile { get; set; } = "NONE";
    public bool RequirePdfAValidation { get; set; }

    public bool EmbedMetadata { get; set; } = true;
    public bool EmbedXmp { get; set; }
    public string MetadataMapJson { get; set; } = "{}";
    public string DeliveryProfileJson { get; set; } = "{}";
    public string IndexProfileJson { get; set; } = "{}";

    public double MinCpuFreePercent { get; set; } = 50;
    public double MinRamFreePercent { get; set; } = 50;
    public int MaxWorkers { get; set; } = 40;
    public int MaxConcurrentJobsPerWorker { get; set; } = 1;
    public bool AllowApiOverrides { get; set; } = true;

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed class StorageProfile
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string StorageType { get; set; } = "SMB";
    public string WindowsRoot { get; set; } = "";
    public string LinuxRoot { get; set; } = "";
    public string SourceWindowsRoot { get; set; } = "";
    public string SourceLinuxRoot { get; set; } = "";
    public string StagingRelativePath { get; set; } = "staging";
    public string? CredentialRef { get; set; }
    public bool Enabled { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed class IndexedRecord
{
    public long Id { get; set; }
    public Guid ProjectId { get; set; }
    public string BatchId { get; set; } = "";
    public string RecordKey { get; set; } = "";
    public int PageStart { get; set; }
    public int PageEnd { get; set; }
    public string MetadataJson { get; set; } = "{}";
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed class ExportRequestEntity
{
    public string? CallbackUrl { get; set; }
    public string? CallbackSecret { get; set; }
    public string ProjectSnapshotJson { get; set; } = "";
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProjectId { get; set; }
    public Project Project { get; set; } = null!;
    public string BatchId { get; set; } = "";
    public string SourcePdfPath { get; set; } = "";
    public string Status { get; set; } = "QUEUED";
    public string OptionsJson { get; set; } = "{}";
    public int TotalJobs { get; set; }
    public int CompletedJobs { get; set; }
    public int FailedJobs { get; set; }
    public DateTime RequestedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedAtUtc { get; set; }
}

public sealed class ExportRecord
{
    public long Id { get; set; }
    public Guid ExportId { get; set; }
    public ExportRequestEntity Export { get; set; } = null!;
    public string RecordKey { get; set; } = "";
    public int PageStart { get; set; }
    public int PageEnd { get; set; }
    public string MetadataJson { get; set; } = "{}";
}

public sealed class ExportJob
{
    public Guid? LeaseToken { get; set; }
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ExportId { get; set; }
    public ExportRequestEntity Export { get; set; } = null!;
    public long ExportRecordId { get; set; }
    public ExportRecord ExportRecord { get; set; } = null!;
    public string Status { get; set; } = "PENDING";
    public int Attempts { get; set; }
    public string? LeaseOwnerAgentId { get; set; }
    public DateTime? LeaseUntilUtc { get; set; }
    public string? OutputPath { get; set; }
    public string? Sha256 { get; set; }
    public long? OutputBytes { get; set; }
    public string? Error { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? StartedAtUtc { get; set; }
    public DateTime? CompletedAtUtc { get; set; }
}

public sealed class AuditEvent
{
    public long Id { get; set; }
    public DateTime AtUtc { get; set; } = DateTime.UtcNow;
    public string Actor { get; set; } = "";
    public string Action { get; set; } = "";
    public string Resource { get; set; } = "";
    public int StatusCode { get; set; }
    public string TraceId { get; set; } = "";
    public string RequestBody { get; set; } = "";
    public string ResponseBody { get; set; } = "";
    public string? ClientIp { get; set; }
    public long DurationMs { get; set; }
    public bool Succeeded { get; set; }
}

public sealed class WorkerAgent
{
    public string Id { get; set; } = "";
    public string Hostname { get; set; } = "";
    public string Version { get; set; } = "";
    public string Platform { get; set; } = "Linux";
    public string? IpAddress { get; set; }
    public bool Enabled { get; set; } = true;
    public string Status { get; set; } = "AVAILABLE";
    public double CpuFreePercent { get; set; }
    public double RamFreePercent { get; set; }
    public int CurrentJobs { get; set; }
    public DateTime FirstSeenAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime LastSeenAtUtc { get; set; } = DateTime.UtcNow;
    public string? LastError { get; set; }
}
