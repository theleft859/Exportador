using Microsoft.EntityFrameworkCore;
using Skaphe.Exporter.Api.Domain;

namespace Skaphe.Exporter.Api.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<StorageProfile> StorageProfiles => Set<StorageProfile>();
    public DbSet<IndexedRecord> IndexedRecords => Set<IndexedRecord>();
    public DbSet<ExportRequestEntity> Exports => Set<ExportRequestEntity>();
    public DbSet<ExportRecord> ExportRecords => Set<ExportRecord>();
    public DbSet<ExportJob> ExportJobs => Set<ExportJob>();
    public DbSet<WorkerAgent> Workers => Set<WorkerAgent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Project>().HasIndex(x => x.Code).IsUnique();
        modelBuilder.Entity<StorageProfile>().HasIndex(x => x.Code).IsUnique();
        modelBuilder.Entity<Project>().HasOne(x => x.StorageProfile).WithMany().HasForeignKey(x => x.StorageProfileId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<IndexedRecord>().HasIndex(x => new { x.ProjectId, x.BatchId, x.RecordKey }).IsUnique();
        modelBuilder.Entity<ExportJob>().HasIndex(x => new { x.Status, x.CreatedAtUtc });
        modelBuilder.Entity<ExportJob>().HasIndex(x => x.LeaseUntilUtc);
        modelBuilder.Entity<WorkerAgent>().HasKey(x => x.Id);

        modelBuilder.Entity<ExportRequestEntity>()
            .HasOne(x => x.Project).WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<ExportRecord>()
            .HasOne(x => x.Export).WithMany().HasForeignKey(x => x.ExportId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<ExportJob>()
            .HasOne(x => x.Export).WithMany().HasForeignKey(x => x.ExportId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<ExportJob>()
            .HasOne(x => x.ExportRecord).WithMany().HasForeignKey(x => x.ExportRecordId).OnDelete(DeleteBehavior.Cascade);
    }
}
