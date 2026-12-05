using Dapper;
using Npgsql;
using SportsWeek.Application.Abstractions;
using SportsWeek.Contracts;
using SportsWeek.Domain.Engine;
using SportsWeek.Domain.Enums;

namespace SportsWeek.Infrastructure.Data;

public sealed class OpsStore : IOpsStore
{
    private readonly NpgsqlDataSource _ds;
    public OpsStore(NpgsqlDataSource ds) => _ds = ds;



    public async Task<TeamOpsState?> GetTeamAsync(Guid id, CancellationToken ct)
    {
        await using var c = await _ds.OpenConnectionAsync(ct);
        return await c.RecordOrDefaultAsync<TeamOpsState>(Q.Cmd(Sql.OpsTeam, new { id }, ct));
    }

    public async Task<bool> SetTeamStatusAsync(Guid id, string status, string? reason, int expectedVersion, CancellationToken ct)
    {
        await using var c = await _ds.OpenConnectionAsync(ct);
        return await c.ExecuteAsync(Q.Cmd(Sql.OpsTeamSetStatus, new { id, status, reason, expected = expectedVersion }, ct)) == 1;
    }

    public async Task<TournamentOpsState?> GetTournamentAsync(Guid id, CancellationToken ct)
    {
        await using var c = await _ds.OpenConnectionAsync(ct);
        return await c.RecordOrDefaultAsync<TournamentOpsState>(Q.Cmd(Sql.OpsTournament, new { id }, ct));
    }

    public async Task<Guid?> CreateTournamentAsync(CreateTournamentRequest r, CancellationToken ct)
    {
        await using var c = await _ds.OpenConnectionAsync(ct);
        return await c.ExecuteScalarAsync<Guid?>(Q.Cmd(Sql.OpsTournamentCreate, new
        { sport = r.SportId, name = r.Name, starts = Q.Utc(r.StartsAtUtc), ends = Q.Utc(r.EndsAtUtc), limit = r.TeamLimit, third = r.ThirdPlaceMatch }, ct));
    }

    public async Task SetTournamentStatusAsync(Guid id, string status, CancellationToken ct)
    {
        await using var c = await _ds.OpenConnectionAsync(ct);
        await c.ExecuteAsync(Q.Cmd(Sql.OpsTournamentStatus, new { id, status }, ct));
    }

    public async Task<IReadOnlyList<TeamRef>> ListTeamsAsync(Guid tournamentId, CancellationToken ct)
    {
        await using var c = await _ds.OpenConnectionAsync(ct);
        return (await c.RecordsAsync<TeamRef>(Q.Cmd(Sql.OpsTeams, new { id = tournamentId }, ct))).AsList();
    }

    public async Task<IReadOnlyList<OpsTournamentDto>> ListTournamentsAsync(CancellationToken ct)
    {
        await using var c = await _ds.OpenConnectionAsync(ct);
        return (await c.RecordsAsync<OpsTournamentDto>(Q.Cmd(Sql.OpsTournaments, null, ct))).AsList();
    }

    public async Task<Guid?> GetFixtureTournamentAsync(Guid fixtureId, CancellationToken ct)
    {
        await using var c = await _ds.OpenConnectionAsync(ct);
        return await c.ExecuteScalarAsync<Guid?>(Q.Cmd(Sql.OpsFixtureTournament, new { id = fixtureId }, ct));
    }

    public async Task<IReadOnlyList<StoredFixture>> ListFixturesAsync(Guid tournamentId, CancellationToken ct)
    {
        await using var c = await _ds.OpenConnectionAsync(ct);
        var rows = await c.RecordsAsync<FixtureRow>(Q.Cmd(Sql.OpsFixtures, new { id = tournamentId }, ct));
        return rows.Select(r => new StoredFixture(new FixtureNode
        {
            Id = r.Id, Round = r.Round, Slot = r.Slot, IsThirdPlace = r.IsThirdPlace,
            HomeTeamId = r.HomeTeamId, AwayTeamId = r.AwayTeamId, WinnerTeamId = r.WinnerTeamId, HomeScore = r.HomeScore, AwayScore = r.AwayScore,
            Status = Enum.Parse<FixtureStatus>(r.Status),
            NextRound = r.NextRound, NextSlot = r.NextSlot, NextIsHome = r.NextIsHome,
            LoserNextRound = r.LoserNextRound, LoserNextSlot = r.LoserNextSlot, LoserNextIsHome = r.LoserNextIsHome
        }, r.Version, r.Venue, r.StartsAtUtc, r.EndsAtUtc)).ToList();
    }

    public async Task InsertFixturesAsync(Guid tournamentId, IReadOnlyList<FixtureNode> nodes, CancellationToken ct)
    {
        await using var c = await _ds.OpenConnectionAsync(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        foreach (var n in nodes)
            await c.ExecuteAsync(Q.Cmd(Sql.OpsFixtureInsert, new
            {
                id = n.Id, tournament = tournamentId, round = n.Round, slot = n.Slot, third = n.IsThirdPlace, home = n.HomeTeamId, away = n.AwayTeamId,
                status = n.Status.ToString(), winner = n.WinnerTeamId, hs = n.HomeScore, @as = n.AwayScore,
                nr = n.NextRound, ns = n.NextSlot, nh = n.NextIsHome, lr = n.LoserNextRound, ls = n.LoserNextSlot, lh = n.LoserNextIsHome
            }, ct, tx));
        await tx.CommitAsync(ct);
    }

    public async Task DeleteUnresolvedFixturesAsync(Guid tournamentId, CancellationToken ct)
    {
        await using var c = await _ds.OpenConnectionAsync(ct);
        await c.ExecuteAsync(Q.Cmd(Sql.OpsFixtureDeleteUnresolved, new { id = tournamentId }, ct));
    }

    public async Task<bool> SaveFixturesAsync(IReadOnlyList<(FixtureNode Node, int ExpectedVersion)> changes, CancellationToken ct)
    {
        await using var c = await _ds.OpenConnectionAsync(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        foreach (var (n, v) in changes)
        {
            var rows = await c.ExecuteAsync(Q.Cmd(Sql.OpsFixtureSave, new
            {
                id = n.Id, home = n.HomeTeamId, away = n.AwayTeamId, status = n.Status.ToString(), winner = n.WinnerTeamId,
                hs = n.HomeScore, @as = n.AwayScore, expected = v
            }, ct, tx));
            if (rows != 1) { await tx.RollbackAsync(ct); return false; } // optimistic concurrency: all-or-nothing
        }
        await tx.CommitAsync(ct);
        return true;
    }

    public async Task<bool> SaveScheduleAsync(Guid fixtureId, string venue, DateTime startUtc, DateTime endUtc, int expectedVersion, CancellationToken ct)
    {
        await using var c = await _ds.OpenConnectionAsync(ct);
        return await c.ExecuteAsync(Q.Cmd(Sql.OpsSchedule, new
        { id = fixtureId, venue, start = Q.Utc(startUtc), end = Q.Utc(endUtc), expected = expectedVersion }, ct)) == 1;
    }

    public async Task SetLiveDetailAsync(Guid fixtureId, string? period, string? clock, CancellationToken ct)
    {
        await using var c = await _ds.OpenConnectionAsync(ct);
        await c.ExecuteAsync(Q.Cmd(Sql.OpsLiveDetail, new { id = fixtureId, period, clock }, ct));
    }

    public async Task<IReadOnlyList<ScheduledSlot>> ListSlotsAsync(DateTime fromUtc, DateTime toUtc, CancellationToken ct)
    {
        await using var c = await _ds.OpenConnectionAsync(ct);
        var rows = await c.RecordsAsync<SlotRow>(Q.Cmd(Sql.OpsSlots, new { from = Q.Utc(fromUtc), to = Q.Utc(toUtc) }, ct));
        return rows.Select(r => new ScheduledSlot(r.Id, r.HomeTeamId, r.AwayTeamId, r.Venue, r.StartUtc, r.EndUtc)).ToList();
    }

    public async Task AddNotificationAsync(Guid userId, string type, string title, string? body, string? entityType, string? entityId, CancellationToken ct)
    {
        await using var c = await _ds.OpenConnectionAsync(ct);
        await c.ExecuteAsync(Q.Cmd(Sql.NotificationInsert, new { user = userId, type, title, body, entityType, entityId }, ct));
        await c.ExecuteAsync(Q.Cmd(Sql.EmailEnqueue, new { user = userId, type, title, body, entityType, entityId }, ct));   // idempotent per (type, entity, user)
    }
}

public sealed class CaptainExtrasStore : ICaptainExtrasStore
{
    private readonly NpgsqlDataSource _ds;
    public CaptainExtrasStore(NpgsqlDataSource ds) => _ds = ds;

    public async Task<IReadOnlyList<NotificationDto>> ListNotificationsAsync(Guid userId, int limit, CancellationToken ct)
    {
        await using var c = await _ds.OpenConnectionAsync(ct);
        return (await c.RecordsAsync<NotificationDto>(Q.Cmd(Sql.Notifications, new { user = userId, limit }, ct))).AsList();
    }

    public async Task<int> MarkAllReadAsync(Guid userId, CancellationToken ct)
    {
        await using var c = await _ds.OpenConnectionAsync(ct);
        return await c.ExecuteAsync(Q.Cmd(Sql.NotificationsMarkRead, new { user = userId }, ct));
    }

    public async Task<IReadOnlyList<FeedFixtureDto>> ListFixturesForOwnerAsync(Guid ownerId, CancellationToken ct)
    {
        await using var c = await _ds.OpenConnectionAsync(ct);
        return (await c.RecordsAsync<FeedFixtureDto>(Q.Cmd(Sql.OwnerFixtures, new { owner = ownerId }, ct))).AsList();
    }
}

public sealed class CatalogStore : ICatalogStore
{
    private readonly NpgsqlDataSource _ds;
    public CatalogStore(NpgsqlDataSource ds) => _ds = ds;

    public async Task<IReadOnlyList<SportAdminDto>> ListSportsAsync(CancellationToken ct)
    {
        await using var c = await _ds.OpenConnectionAsync(ct);
        return (await c.RecordsAsync<SportAdminDto>(Q.Cmd(Sql.SportsAdminList, null, ct))).AsList();
    }

    public async Task<SportAdminDto?> GetSportAsync(Guid id, CancellationToken ct)
    {
        await using var c = await _ds.OpenConnectionAsync(ct);
        return await c.RecordOrDefaultAsync<SportAdminDto>(Q.Cmd(Sql.SportAdminById, new { id }, ct));
    }

    public async Task<Guid?> CreateSportAsync(string name, string slug, SportRequest r, CancellationToken ct)
    {
        await using var c = await _ds.OpenConnectionAsync(ct);
        return await c.ExecuteScalarAsync<Guid?>(Q.Cmd(Sql.SportCreate, new { name, slug, description = r.Description, min = r.MinPlayers, max = r.MaxPlayers, active = r.IsActive }, ct));
    }

    public async Task<CatalogWriteOutcome> UpdateSportAsync(Guid id, string name, string slug, SportRequest r, CancellationToken ct)
    {
        await using var c = await _ds.OpenConnectionAsync(ct);
        try
        {
            var n = await c.ExecuteAsync(Q.Cmd(Sql.SportUpdate, new { id, name, slug, description = r.Description, min = r.MinPlayers, max = r.MaxPlayers, active = r.IsActive }, ct));
            return n == 1 ? CatalogWriteOutcome.Ok : CatalogWriteOutcome.NotFound;
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation) { return CatalogWriteOutcome.DuplicateName; }
    }

    public async Task<CatalogWriteOutcome> DeleteSportAsync(Guid id, CancellationToken ct)
    {
        await using var c = await _ds.OpenConnectionAsync(ct);
        try { return await c.ExecuteAsync(Q.Cmd(Sql.SportDelete, new { id }, ct)) == 1 ? CatalogWriteOutcome.Ok : CatalogWriteOutcome.NotFound; }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.ForeignKeyViolation) { return CatalogWriteOutcome.InUse; }   // RESTRICT keeps history safe
    }

    public async Task<CatalogWriteOutcome> DeleteDraftTournamentAsync(Guid id, CancellationToken ct)
    {
        await using var c = await _ds.OpenConnectionAsync(ct);
        if (await c.ExecuteScalarAsync<string?>(Q.Cmd(Sql.TournamentStatusOf, new { id }, ct)) is null) return CatalogWriteOutcome.NotFound;
        return await c.ExecuteAsync(Q.Cmd(Sql.TournamentDeleteDraft, new { id }, ct)) == 1 ? CatalogWriteOutcome.Ok : CatalogWriteOutcome.InUse;
    }
}


/// <summary>Claims due emails with row locks (safe with several API instances), sends them, records the outcome.</summary>
public sealed class EmailOutboxStore
{
    private readonly NpgsqlDataSource _ds;
    public EmailOutboxStore(NpgsqlDataSource ds) => _ds = ds;

    public async Task<int> ProcessDueAsync(Func<OutboxItem, Task<string?>> send, Func<int, DateTime, DateTime?> nextAttempt, int limit, CancellationToken ct)
    {
        await using var c = await _ds.OpenConnectionAsync(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        var due = (await c.RecordsAsync<OutboxItem>(Q.Cmd(Sql.EmailClaimDue, new { limit }, ct, tx))).AsList();
        foreach (var m in due)
        {
            var error = await send(m);   // null = sent; otherwise a short, redacted reason
            if (error is null) { await c.ExecuteAsync(Q.Cmd(Sql.EmailMarkSent, new { id = m.Id }, ct, tx)); continue; }
            var next = nextAttempt(m.RetryCount, DateTime.UtcNow);
            if (next is null) await c.ExecuteAsync(Q.Cmd(Sql.EmailMarkFailed, new { id = m.Id, reason = error }, ct, tx));
            else await c.ExecuteAsync(Q.Cmd(Sql.EmailMarkRetry, new { id = m.Id, next = Q.Utc(next), reason = error }, ct, tx));
        }
        await tx.CommitAsync(ct);
        return due.Count;
    }
}
