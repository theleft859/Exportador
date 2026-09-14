using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Skaphe.Exporter.Api.Data;

namespace Skaphe.Exporter.Api.Services;

// One cross-instance PostgreSQL transaction lock protects all scheduler invariants.
// Deliberately serializes mutations for the MVP; reads remain concurrent.
public static class MutationLock
{
    public static async Task<IDbContextTransaction> AcquireAsync(AppDbContext db, CancellationToken ct)
    {
        var tx = await db.Database.BeginTransactionAsync(ct);
        try
        {
            await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(734287192)", ct);
            return tx;
        }
        catch { await tx.DisposeAsync(); throw; }
    }
}
