using System.Text;
using System.Text.Json;
using SportsWeek.Application.Abstractions;
using SportsWeek.Contracts;
using SportsWeek.Domain.Enums;

namespace SportsWeek.Application.Services;

/// <summary>
/// Sports catalog + cleanup of unused drafts (Scorer only). This is how real data replaces the seed:
/// create your own sports, then tournaments. Anything with teams or fixtures is history and cannot be deleted here.
/// </summary>
public sealed class CatalogService
{
    private readonly ICatalogStore _store;
    private readonly IAuditWriter _audit;
    public CatalogService(ICatalogStore store, IAuditWriter audit) { _store = store; _audit = audit; }

    private static ServiceResult<T> No<T>() => ServiceResult<T>.Forbidden("Scorer access required.");
    private Task Audit(Actor a, string action, string type, Guid id, object? meta = null) =>
        _audit.WriteAsync(new AuditEntry(a.UserId, action, type, id.ToString(), "success", a.CorrelationId, a.IpAddress, meta is null ? null : JsonSerializer.Serialize(meta)));

    public static string Slugify(string name)
    {
        var sb = new StringBuilder(); var dash = false;
        foreach (var ch in name.Trim().ToLowerInvariant())
        {
            if (ch is >= 'a' and <= 'z' or >= '0' and <= '9') { sb.Append(ch); dash = false; }
            else if (!dash && sb.Length > 0) { sb.Append('-'); dash = true; }
        }
        return sb.ToString().TrimEnd('-');
    }

    public static Dictionary<string, string[]> Validate(SportRequest r)
    {
        var e = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(r.Name) || r.Name.Trim().Length is < 2 or > 40 || Slugify(r.Name).Length == 0) e["name"] = ["Name must be 2–40 characters and contain letters or digits."];
        if ((r.Description?.Length ?? 0) > 200) e["description"] = ["Description must be at most 200 characters."];
        if (r.MinPlayers < 1 || r.MinPlayers > 30) e["minPlayers"] = ["Minimum players must be between 1 and 30."];
        if (r.MaxPlayers < r.MinPlayers || r.MaxPlayers > 30) e["maxPlayers"] = ["Maximum players must be at least the minimum, and at most 30."];
        return e;
    }

    public async Task<ServiceResult<IReadOnlyList<SportAdminDto>>> ListSportsAsync(Actor actor, CancellationToken ct) =>
        actor.Role != UserRole.Scorer ? No<IReadOnlyList<SportAdminDto>>() : ServiceResult<IReadOnlyList<SportAdminDto>>.Ok(await _store.ListSportsAsync(ct));

    public async Task<ServiceResult<Guid>> CreateSportAsync(Actor actor, SportRequest r, CancellationToken ct)
    {
        if (actor.Role != UserRole.Scorer) return No<Guid>();
        var errs = Validate(r); if (errs.Count > 0) return ServiceResult<Guid>.Invalid(errs);
        var id = await _store.CreateSportAsync(r.Name.Trim(), Slugify(r.Name), r, ct);
        if (id is null) return ServiceResult<Guid>.Conflict("sport.duplicate", "A sport with this name already exists.");
        await Audit(actor, "ops.sport.created", "sport", id.Value, new { name = r.Name.Trim() });
        return ServiceResult<Guid>.Ok(id.Value);
    }

    public async Task<ServiceResult<bool>> UpdateSportAsync(Actor actor, Guid id, SportRequest r, CancellationToken ct)
    {
        if (actor.Role != UserRole.Scorer) return No<bool>();
        var errs = Validate(r); if (errs.Count > 0) return ServiceResult<bool>.Invalid(errs);
        var cur = await _store.GetSportAsync(id, ct);
        if (cur is null) return ServiceResult<bool>.NotFound("Sport not found.");
        // Roster limits are a registration rule: once teams exist they must not change underneath captains.
        if (cur.TeamCount > 0 && (cur.MinPlayers != r.MinPlayers || cur.MaxPlayers != r.MaxPlayers))
            return ServiceResult<bool>.Rule("sport.in_use", "Roster limits can't change while teams are registered for this sport.");
        var res = await _store.UpdateSportAsync(id, r.Name.Trim(), Slugify(r.Name), r, ct);
        return res switch
        {
            CatalogWriteOutcome.NotFound => ServiceResult<bool>.NotFound("Sport not found."),
            CatalogWriteOutcome.DuplicateName => ServiceResult<bool>.Conflict("sport.duplicate", "A sport with this name already exists."),
            _ => await Done(actor, "ops.sport.updated", "sport", id, new { active = r.IsActive })
        };
    }

    public async Task<ServiceResult<bool>> DeleteSportAsync(Actor actor, Guid id, CancellationToken ct)
    {
        if (actor.Role != UserRole.Scorer) return No<bool>();
        return await _store.DeleteSportAsync(id, ct) switch
        {
            CatalogWriteOutcome.NotFound => ServiceResult<bool>.NotFound("Sport not found."),
            CatalogWriteOutcome.InUse => ServiceResult<bool>.Rule("sport.in_use", "This sport has tournaments, so it can't be deleted. Deactivate it instead to hide it."),
            _ => await Done(actor, "ops.sport.deleted", "sport", id)
        };
    }

    public async Task<ServiceResult<bool>> DeleteDraftTournamentAsync(Actor actor, Guid id, CancellationToken ct)
    {
        if (actor.Role != UserRole.Scorer) return No<bool>();
        return await _store.DeleteDraftTournamentAsync(id, ct) switch
        {
            CatalogWriteOutcome.NotFound => ServiceResult<bool>.NotFound("Tournament not found."),
            CatalogWriteOutcome.InUse => ServiceResult<bool>.Rule("tournament.in_use", "Only a draft tournament with no teams or fixtures can be deleted. Use Cancel for anything that has started."),
            _ => await Done(actor, "ops.tournament.deleted", "tournament", id)
        };
    }

    private async Task<ServiceResult<bool>> Done(Actor a, string action, string type, Guid id, object? meta = null) { await Audit(a, action, type, id, meta); return ServiceResult<bool>.Ok(true); }
}
