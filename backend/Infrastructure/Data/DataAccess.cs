using System.Text.Json;
using Dapper;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;
using SportsWeek.Application.Abstractions;

namespace SportsWeek.Infrastructure.Data;

public static class DapperConfig
{
    private static int _initialised;

    /// <summary>snake_case columns ↔ PascalCase record parameters. Call once at startup.</summary>
    public static void Init()
    {
        if (Interlocked.Exchange(ref _initialised, 1) == 1) return;
        DefaultTypeMap.MatchNamesWithUnderscores = true;
    }
}

internal static class Q
{
    /// <summary>Escapes LIKE wildcards so user input is matched literally (paired with `escape '\'` in SQL).</summary>
    public static string? Pattern(string? search) =>
        string.IsNullOrWhiteSpace(search)
            ? null
            : "%" + search.Trim().Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal)
                          .Replace("_", "\\_", StringComparison.Ordinal) + "%";

    public static DateTime? Utc(DateTime? d) => d is null ? null : DateTime.SpecifyKind(d.Value.ToUniversalTime(), DateTimeKind.Utc);

    public static CommandDefinition Cmd(string sql, object? p, CancellationToken ct, NpgsqlTransaction? tx = null) =>
        new(sql, p, tx, commandTimeout: 15, cancellationToken: ct);
}

/// <summary>Reads records through <see cref="RecordMapper"/> (snake_case-aware) instead of Dapper's order-and-name-exact constructor mapping.</summary>
internal static class RecordQuery
{
    public static async Task<List<T>> RecordsAsync<T>(this NpgsqlConnection c, CommandDefinition cmd) { using var r = await c.ExecuteReaderAsync(cmd); return RecordMapper.ReadAll<T>(r); }
    public static async Task<T> RecordAsync<T>(this NpgsqlConnection c, CommandDefinition cmd) { using var r = await c.ExecuteReaderAsync(cmd); return RecordMapper.ReadSingle<T>(r); }
    public static async Task<T?> RecordOrDefaultAsync<T>(this NpgsqlConnection c, CommandDefinition cmd) where T : class { using var r = await c.ExecuteReaderAsync(cmd); return RecordMapper.ReadSingleOrDefault<T>(r); }
}

/// <summary>Append-only audit writer. Throws on failure so sensitive reads fail CLOSED when they cannot be recorded.</summary>
public sealed class AuditWriter : IAuditWriter
{
    private readonly NpgsqlDataSource _ds;
    public AuditWriter(NpgsqlDataSource ds) => _ds = ds;

    public async Task WriteAsync(AuditEntry e, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(e);
        await using var conn = await _ds.OpenConnectionAsync(ct);
        string? meta = e.MetadataJson;
        if (meta is not null)
        {
            try { using var _ = JsonDocument.Parse(meta); } // never store malformed JSON
            catch (JsonException) { meta = JsonSerializer.Serialize(new { raw = "invalid-metadata-omitted" }); }
        }
        await conn.ExecuteAsync(Q.Cmd(Sql.AuditInsert, new
        {
            action = e.Action, actor = e.ActorId, entityType = e.EntityType, entityId = e.EntityId,
            result = e.Result, correlationId = e.CorrelationId, ip = e.IpAddress, metadata = meta
        }, ct));
    }
}

public sealed class DbHealthCheck : IHealthCheck
{
    private readonly NpgsqlDataSource _ds;
    public DbHealthCheck(NpgsqlDataSource ds) => _ds = ds;

    private const string SchemaProbe = """
        select count(*)::int from information_schema.tables
        where table_schema = 'public' and table_name in ('profiles','sports','tournaments','teams','team_players','fixtures','audit_events','notifications','email_outbox')
        """;

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
    {
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(4));
            await using var conn = await _ds.OpenConnectionAsync(cts.Token);
            var tables = await conn.ExecuteScalarAsync<int>(new CommandDefinition(SchemaProbe, cancellationToken: cts.Token));
            // Reachable but empty/partial database: say exactly that (the usual first-run problem) instead of a vague "offline".
            return tables == 9 ? HealthCheckResult.Healthy()
                : HealthCheckResult.Unhealthy($"database reachable but schema not migrated ({tables}/9 tables) — run supabase/setup/setup_all.sql in the Supabase SQL Editor");
        }
        catch (Exception) // never leak the exception (connection strings, hosts) to the caller; details are in the server log
        {
            return HealthCheckResult.Unhealthy("database unreachable — check ConnectionStrings__Supabase (host, user, password, IPv6 vs pooler)");
        }
    }
}
