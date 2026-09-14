using System.Data.Common;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Skaphe.Exporter.Api.Data;
using Skaphe.Exporter.Api.Domain;

namespace Skaphe.Exporter.Api.Services;

public sealed record IndexRow(string RecordKey, int PageStart, int PageEnd, string MetadataJson);

public interface IIndexSourceService
{
    Task<IReadOnlyList<IndexRow>> ReadAsync(Project project, string batchId, CancellationToken ct);
}

public sealed class IndexSourceService(AppDbContext db, IConfiguration configuration) : IIndexSourceService
{
    public async Task<IReadOnlyList<IndexRow>> ReadAsync(Project project, string batchId, CancellationToken ct)
    {
        if (project.IndexSourceType.Equals("Internal", StringComparison.OrdinalIgnoreCase))
        {
            return await db.IndexedRecords.AsNoTracking()
                .Where(x => x.ProjectId == project.Id && x.BatchId == batchId)
                .OrderBy(x => x.PageStart)
                .Select(x => new IndexRow(x.RecordKey, x.PageStart, x.PageEnd, x.MetadataJson))
                .ToListAsync(ct);
        }

        if (string.IsNullOrWhiteSpace(project.IndexConnectionKey) || string.IsNullOrWhiteSpace(project.IndexQuery))
            throw new InvalidOperationException("El proyecto no tiene configurada la conexión/consulta de indexación externa.");

        var connectionString = configuration[$"SourceConnections:{project.IndexConnectionKey}"];
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException($"No existe SourceConnections:{project.IndexConnectionKey} en la configuración del servidor.");

        if (!LooksReadOnly(project.IndexQuery))
            throw new InvalidOperationException("La consulta de indexación debe ser SELECT/WITH y de solo lectura.");

        await using DbConnection conn = project.IndexSourceType.ToLowerInvariant() switch
        {
            "postgresql" => new NpgsqlConnection(connectionString),
            "sqlserver" => new SqlConnection(connectionString),
            _ => throw new InvalidOperationException($"IndexSourceType no soportado: {project.IndexSourceType}")
        };

        await conn.OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = project.IndexQuery;
        var p = cmd.CreateParameter();
        p.ParameterName = "@batchId";
        p.Value = batchId;
        cmd.Parameters.Add(p);

        var rows = new List<IndexRow>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var recordKey = Convert.ToString(reader["record_key"]) ?? throw new InvalidOperationException("record_key nulo");
            var pageStart = Convert.ToInt32(reader["page_start"]);
            var pageEnd = Convert.ToInt32(reader["page_end"]);
            var metadataJson = reader["metadata_json"] is DBNull ? "{}" : Convert.ToString(reader["metadata_json"]) ?? "{}";
            JsonDocument.Parse(metadataJson).Dispose();
            rows.Add(new IndexRow(recordKey, pageStart, pageEnd, metadataJson));
        }
        return rows;
    }

    private static bool LooksReadOnly(string sql)
    {
        var s = sql.TrimStart();
        if (!(s.StartsWith("select", StringComparison.OrdinalIgnoreCase) || s.StartsWith("with", StringComparison.OrdinalIgnoreCase))) return false;
        var forbidden = new[] { " insert ", " update ", " delete ", " drop ", " alter ", " truncate ", " merge ", " execute ", " exec " };
        var normalized = " " + s.Replace('\r',' ').Replace('\n',' ').ToLowerInvariant() + " ";
        return forbidden.All(x => !normalized.Contains(x, StringComparison.Ordinal));
    }
}
