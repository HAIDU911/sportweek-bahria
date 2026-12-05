namespace SportsWeek.Infrastructure.Data;

// Row shapes used only inside the data layer (kept in one file so they can be verified against the SQL — see supabase/tests/sql-harness/query_shapes.py).
internal sealed record UserRow(Guid Id, string DisplayName, string Email, string Role, string RoleSource, bool EmailVerified,
    bool IsActive, string GoogleSubject, DateTime? LastSignInAtUtc, DateTime CreatedAtUtc);

internal sealed record CountsRow(int TotalUsers, int ActiveCaptains, int TotalTeams, int TotalParticipants, int TotalTournaments,
    int PendingTeams, int ApprovedTeams, int RejectedTeams, int WithdrawnTeams, int StalePendingTeams, int EmailFailures);

internal sealed record FixtureRow(Guid Id, int Round, int Slot, bool IsThirdPlace, string Status, Guid? HomeTeamId, Guid? AwayTeamId,
    Guid? WinnerTeamId, int? HomeScore, int? AwayScore, int? NextRound, int? NextSlot, bool NextIsHome,
    int? LoserNextRound, int? LoserNextSlot, bool LoserNextIsHome, int Version, string? Venue, DateTime? StartsAtUtc, DateTime? EndsAtUtc);

internal sealed record SlotRow(Guid Id, Guid? HomeTeamId, Guid? AwayTeamId, string? Venue, DateTime StartUtc, DateTime EndUtc);
internal sealed record ProfileRow(Guid Id, string Email, string DisplayName, string Role, bool EmailVerified, bool IsActive);
internal sealed record IdemRow(Guid Id, Guid TournamentId);
public sealed record OutboxItem(Guid Id, string ToEmail, string Template, string? Title, string? Body, int RetryCount);
