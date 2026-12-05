using SportsWeek.Application.Abstractions;
using SportsWeek.Contracts;
using SportsWeek.Domain.Enums;

namespace SportsWeek.Application.Services;

/// <summary>Read-only aggregate view for Stakeholders (faculty, sponsors) and Admins. Contains no names, emails or enrollment numbers.</summary>
public sealed class InsightsService
{
    private readonly IAdminReadStore _store;
    public InsightsService(IAdminReadStore store) => _store = store;

    public async Task<ServiceResult<InsightsDto>> GetAsync(Actor actor, CancellationToken ct)
    {
        if (actor.Role is not (UserRole.Stakeholder or UserRole.Admin)) return ServiceResult<InsightsDto>.Forbidden("Stakeholder or administrator access required.");
        var d = await _store.GetDashboardAsync(ct);
        return ServiceResult<InsightsDto>.Ok(new InsightsDto(d.GeneratedAtUtc, d.TotalTeams, d.ApprovedTeams, d.PendingTeams, d.TotalParticipants,
            d.TotalTournaments, d.ParticipantsByDepartment, d.RegistrationsPerDay));
    }
}
