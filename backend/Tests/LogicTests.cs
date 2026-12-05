using SportsWeek.Application.Security;
using SportsWeek.Application.Abstractions;
using SportsWeek.Application.Services;
using SportsWeek.Contracts;
using SportsWeek.Domain.Engine;
using SportsWeek.Domain.Enums;
using Xunit;

namespace SportsWeek.Tests;

/// <summary>Business-rule and authorisation edge cases found in the pre-production audit.</summary>
public class AuthorisationLogicTests
{
    private static Actor Who(UserRole r, Guid? id = null) => new(id ?? Guid.NewGuid(), "x@gmail.com", r, true, null, "c");

    [Fact]
    public async Task A_captain_only_ever_lists_their_own_teams_the_scope_comes_from_the_token()
    {
        var store = new FakeCaptainStore(); var svc = new CaptainService(store, new FakeAudit()); var me = Who(UserRole.Captain);
        await svc.ListOwnTeamsAsync(me, default);
        Assert.Equal(me.UserId, store.LastOwner);
        Assert.Equal(ResultKind.Forbidden, (await svc.ListOwnTeamsAsync(Who(UserRole.Admin), default)).Kind);
        Assert.Equal(ResultKind.Forbidden, (await svc.ListOwnTeamsAsync(Who(UserRole.Scorer), default)).Kind);
    }

    [Theory]
    [InlineData(UserRole.Admin)] [InlineData(UserRole.Stakeholder)]
    public async Task Admin_and_stakeholder_cannot_withdraw_register_or_review(UserRole role)
    {
        var st = new FakeOpsStore(); var team = st.AddTeam("T", "Pending"); var svc = new TournamentOpsService(st, new FakeAudit());
        Assert.Equal(ResultKind.Forbidden, (await svc.WithdrawAsync(Who(role), team, null, default)).Kind);
        Assert.Equal("Pending", st.Teams[team].Status);
        Assert.Equal(ResultKind.Forbidden, (await new CaptainService(new FakeCaptainStore(), new FakeAudit())
            .RegisterTeamAsync(Who(role), Guid.NewGuid(), new("Team", "CS", []), "key-12345678", default)).Kind);
    }

    [Fact]
    public async Task A_captain_cannot_review_approve_or_withdraw_someone_elses_team()
    {
        var st = new FakeOpsStore(); var owner = Guid.NewGuid(); var team = st.AddTeam("Mine", "Pending", owner);
        var svc = new TournamentOpsService(st, new FakeAudit()); var stranger = Who(UserRole.Captain);
        Assert.Equal(ResultKind.Forbidden, (await svc.ReviewTeamAsync(stranger, team, new("approve", null, 1), default)).Kind);
        Assert.Equal(ResultKind.Forbidden, (await svc.WithdrawAsync(stranger, team, null, default)).Kind);
        Assert.Equal("Pending", st.Teams[team].Status);
        Assert.Equal(ResultKind.NotFound, (await svc.WithdrawAsync(stranger, Guid.NewGuid(), null, default)).Kind);
    }

    [Fact]
    public async Task Rejected_and_withdrawn_teams_cannot_be_withdrawn_or_reviewed_again()
    {
        var st = new FakeOpsStore(); var o = Guid.NewGuid(); var rej = st.AddTeam("R", "Rejected", o); var wd = st.AddTeam("W", "Withdrawn", o);
        var svc = new TournamentOpsService(st, new FakeAudit()); var cap = Who(UserRole.Captain, o); var scorer = Who(UserRole.Scorer);
        Assert.Equal("team.not_withdrawable", (await svc.WithdrawAsync(cap, rej, null, default)).Code);
        Assert.Equal("team.not_withdrawable", (await svc.WithdrawAsync(cap, wd, null, default)).Code);
        st.TStatus = "RegistrationOpen";
        Assert.Equal("team.not_pending", (await svc.ReviewTeamAsync(scorer, wd, new("approve", null, 2), default)).Code);
        Assert.Equal("team.not_pending", (await svc.ReviewTeamAsync(scorer, rej, new("approve", null, 1), default)).Code);
    }

    [Fact]
    public async Task Withdrawing_after_a_tournament_finished_or_was_cancelled_is_refused()
    {
        foreach (var status in new[] { "Completed", "Cancelled" })
        {
            var st = new FakeOpsStore { TStatus = status }; var o = Guid.NewGuid(); var t = st.AddTeam("T", "Approved", o);
            Assert.Equal("tournament.closed", (await new TournamentOpsService(st, new FakeAudit()).WithdrawAsync(Who(UserRole.Captain, o), t, null, default)).Code);
        }
    }
}

public class RegistrationLogicTests
{
    private static Actor Cap() => new(Guid.NewGuid(), "c@gmail.com", UserRole.Captain, true, null, "c");
    private static RegisterTeamRequest Req() => new("Falcons", "CS", Enumerable.Range(1, 4).Select(i => new PlayerInput($"Player {i}", $"01-0000{i:00}", "CS")).ToList());

    [Fact]
    public async Task A_second_active_team_in_the_same_tournament_is_a_conflict_not_a_success()
    {
        var store = new FakeCaptainStore { Next = new(CreateTeamOutcome.AlreadyRegistered, null) };
        var r = await new CaptainService(store, new FakeAudit()).RegisterTeamAsync(Cap(), Guid.NewGuid(), Req(), "key-12345678", default);
        Assert.Equal(ResultKind.Conflict, r.Kind); Assert.Equal("team.already_registered", r.Code);
    }

    [Fact]
    public async Task Reusing_an_idempotency_key_for_another_tournament_is_rejected_not_replayed()
    {
        var store = new FakeCaptainStore { Next = new(CreateTeamOutcome.IdempotencyKeyReused, null) }; var audit = new FakeAudit();
        var r = await new CaptainService(store, audit).RegisterTeamAsync(Cap(), Guid.NewGuid(), Req(), "key-12345678", default);
        Assert.Equal("idempotency.key_reused", r.Code); Assert.Empty(audit.Entries);
    }

    [Theory]
    [InlineData("a b c")] [InlineData("<script>alert(1)</script>")]
    public void Player_names_and_enrollments_are_validated_not_trusted(string bad)
    {
        var rules = new TournamentRules(Guid.NewGuid(), "RegistrationOpen", true, 8, 1, 5, 0);
        var e = CaptainService.Validate(new("Team", "CS", [new PlayerInput("OK Name", bad, "CS")]), "key-12345678", rules);
        Assert.True(e.ContainsKey("players[0].enrollmentNo"));
    }
}

public class TournamentStateLogicTests
{
    private static Actor Scorer() => new(Guid.NewGuid(), "s@gmail.com", UserRole.Scorer, true, null, "c");
    private static async Task<(TournamentOpsService svc, FakeOpsStore st, List<OpsFixtureDto> fx)> Running(int teams = 4)
    {
        var st = new FakeOpsStore(); for (var i = 1; i <= teams; i++) st.AddTeam($"Team {i}");
        var svc = new TournamentOpsService(st, new FakeAudit()); await svc.GenerateFixturesAsync(Scorer(), st.TournamentId, default);
        return (svc, st, (await svc.ListFixturesAsync(Scorer(), st.TournamentId, default)).Value!.ToList());
    }

    [Theory]
    [InlineData("Cancelled")] [InlineData("Completed")] [InlineData("RegistrationClosed")]
    public async Task Nothing_can_be_scheduled_started_or_scored_unless_the_tournament_is_in_progress(string status)
    {
        var (svc, st, fx) = await Running(); var f = fx.First(x => x.Status == "Ready"); st.TStatus = status; var t0 = DateTime.UtcNow.AddDays(1);
        Assert.Equal("tournament.not_in_progress", (await svc.ScheduleAsync(Scorer(), f.Id, new("Court", t0, t0.AddHours(1), f.Version), default)).Code);
        Assert.Equal("tournament.not_in_progress", (await svc.StartAsync(Scorer(), f.Id, f.Version, default)).Code);
        Assert.Equal("tournament.not_in_progress", (await svc.RecordResultAsync(Scorer(), f.Id, new("Completed", 1, 0, null, f.Version), default)).Code);
    }

    [Fact]
    public async Task A_withdrawn_team_cannot_be_given_a_played_result_only_a_walkover()
    {
        var (svc, st, fx) = await Running();
        var third = fx.Where(x => x.Status == "Ready").ToList(); var f = third[0];
        st.Teams[f.HomeTeamId!.Value] = st.Teams[f.HomeTeamId!.Value] with { Status = "Withdrawn" };   // withdrawn without the walkover having been applied
        Assert.Equal("score.withdrawn_team", (await svc.RecordResultAsync(Scorer(), f.Id, new("Completed", 2, 0, null, f.Version), default)).Code);
        Assert.Equal("fixture.withdrawn_team", (await svc.StartAsync(Scorer(), f.Id, f.Version, default)).Code);
        Assert.True((await svc.RecordResultAsync(Scorer(), f.Id, new("Walkover", null, null, f.AwayTeamId, f.Version), default)).IsOk);
    }

    [Fact]
    public async Task A_team_cannot_be_in_two_live_matches_at_once()
    {
        var (svc, st, fx) = await Running(); var ready = fx.Where(x => x.Status == "Ready").ToList();
        Assert.True((await svc.StartAsync(Scorer(), ready[0].Id, ready[0].Version, default)).IsOk);
        st.Fixtures[ready[1].Id].Node.HomeTeamId = ready[0].HomeTeamId;   // contrived: same team scheduled in a second fixture
        var r = await svc.StartAsync(Scorer(), ready[1].Id, ready[1].Version, default);
        Assert.Equal("fixture.team_busy", r.Code);
    }

    [Fact]
    public async Task A_live_match_cannot_be_started_twice_or_rescheduled()
    {
        var (svc, _, fx) = await Running(); var f = fx.First(x => x.Status == "Ready"); var t0 = DateTime.UtcNow.AddDays(1);
        Assert.True((await svc.StartAsync(Scorer(), f.Id, f.Version, default)).IsOk);
        Assert.Equal("fixture.not_startable", (await svc.StartAsync(Scorer(), f.Id, f.Version + 1, default)).Code);
        Assert.Equal("fixture.not_schedulable", (await svc.ScheduleAsync(Scorer(), f.Id, new("Court", t0, t0.AddHours(1), f.Version + 1), default)).Code);
    }

    [Fact]
    public async Task Withdrawing_a_team_that_already_advanced_leaves_a_manual_walkover_not_a_phantom_win()
    {
        var (svc, st, fx) = await Running();
        var m1 = fx.First(x => x.Round == 1 && x.Slot == 1); var m2 = fx.First(x => x.Round == 1 && x.Slot == 2);
        await svc.RecordResultAsync(Scorer(), m1.Id, new("Completed", 2, 0, null, m1.Version), default);
        var winner = m1.HomeTeamId!.Value;
        var res = await svc.WithdrawAsync(Scorer(), winner, "injury", default);
        Assert.True(res.IsOk); Assert.Equal(1, res.Value!.ManualWalkoversNeeded);
        var final = (await svc.ListFixturesAsync(Scorer(), st.TournamentId, default)).Value!.First(x => x.Round == 2 && !x.IsThirdPlace);
        Assert.Equal("Pending", final.Status);                // no result invented
        Assert.Null(final.WinnerTeamId); Assert.NotNull(m2);
    }

    [Fact]
    public async Task Reviewing_after_registration_closed_but_before_the_draw_is_allowed_and_unreviewed_teams_are_not_drawn()
    {
        var st = new FakeOpsStore { TStatus = "RegistrationClosed" }; st.AddTeam("A"); st.AddTeam("B"); var pending = st.AddTeam("C", "Pending");
        var svc = new TournamentOpsService(st, new FakeAudit());
        Assert.Equal("Approved", (await svc.ReviewTeamAsync(Scorer(), pending, new("approve", null, 1), default)).Value);
        var n = (await svc.GenerateFixturesAsync(Scorer(), st.TournamentId, default)).Value;
        Assert.Equal(3, n);   // 3 approved teams → 2 round-1 slots + final
    }
}

internal sealed class FakeCatalogStore : ICatalogStore
{
    public Dictionary<Guid, SportAdminDto> Sports = [];
    public Task<IReadOnlyList<SportAdminDto>> ListSportsAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<SportAdminDto>>(Sports.Values.ToList());
    public Task<SportAdminDto?> GetSportAsync(Guid id, CancellationToken ct) => Task.FromResult(Sports.GetValueOrDefault(id));
    public Task<Guid?> CreateSportAsync(string name, string slug, SportRequest r, CancellationToken ct)
    {
        if (Sports.Values.Any(s => s.Slug == slug)) return Task.FromResult<Guid?>(null);
        var id = Guid.NewGuid(); Sports[id] = new(id, name, slug, r.Description, r.MinPlayers, r.MaxPlayers, r.IsActive, 0, 0); return Task.FromResult<Guid?>(id);
    }
    public Task<CatalogWriteOutcome> UpdateSportAsync(Guid id, string name, string slug, SportRequest r, CancellationToken ct)
    {
        if (!Sports.TryGetValue(id, out var s)) return Task.FromResult(CatalogWriteOutcome.NotFound);
        if (Sports.Values.Any(o => o.Id != id && o.Slug == slug)) return Task.FromResult(CatalogWriteOutcome.DuplicateName);
        Sports[id] = s with { Name = name, Slug = slug, Description = r.Description, MinPlayers = r.MinPlayers, MaxPlayers = r.MaxPlayers, IsActive = r.IsActive }; return Task.FromResult(CatalogWriteOutcome.Ok);
    }
    public Task<CatalogWriteOutcome> DeleteSportAsync(Guid id, CancellationToken ct) =>
        Task.FromResult(!Sports.TryGetValue(id, out var s) ? CatalogWriteOutcome.NotFound : s.TournamentCount > 0 ? CatalogWriteOutcome.InUse : Sports.Remove(id) ? CatalogWriteOutcome.Ok : CatalogWriteOutcome.NotFound);
    public Guid? DraftId; public bool DraftUsed;
    public Task<CatalogWriteOutcome> DeleteDraftTournamentAsync(Guid id, CancellationToken ct) =>
        Task.FromResult(id != DraftId ? CatalogWriteOutcome.NotFound : DraftUsed ? CatalogWriteOutcome.InUse : CatalogWriteOutcome.Ok);
}

public class CatalogTests
{
    private static Actor A(UserRole r) => new(Guid.NewGuid(), "x@gmail.com", r, true, null, "c");
    private static SportRequest Req(string n = "Volleyball", int min = 6, int max = 12) => new(n, "Net sport", min, max, true);

    [Theory] [InlineData("Table Tennis", "table-tennis")] [InlineData("  Tug of War!! ", "tug-of-war")] [InlineData("5-a-side", "5-a-side")] [InlineData("***", "")]
    public void Slugs_are_url_safe(string name, string slug) => Assert.Equal(slug, CatalogService.Slugify(name));

    [Theory] [InlineData(UserRole.Admin)] [InlineData(UserRole.Captain)] [InlineData(UserRole.Stakeholder)]
    public async Task Only_scorers_manage_the_catalog(UserRole role)
    {
        var svc = new CatalogService(new FakeCatalogStore(), new FakeAudit());
        Assert.Equal(ResultKind.Forbidden, (await svc.CreateSportAsync(A(role), Req(), default)).Kind);
        Assert.Equal(ResultKind.Forbidden, (await svc.ListSportsAsync(A(role), default)).Kind);
        Assert.Equal(ResultKind.Forbidden, (await svc.DeleteSportAsync(A(role), Guid.NewGuid(), default)).Kind);
        Assert.Equal(ResultKind.Forbidden, (await svc.DeleteDraftTournamentAsync(A(role), Guid.NewGuid(), default)).Kind);
    }

    [Fact]
    public async Task Sports_are_validated_and_duplicates_rejected()
    {
        var st = new FakeCatalogStore(); var svc = new CatalogService(st, new FakeAudit()); var s = A(UserRole.Scorer);
        Assert.Equal(ResultKind.Invalid, (await svc.CreateSportAsync(s, Req("", 6, 12), default)).Kind);
        Assert.Equal(ResultKind.Invalid, (await svc.CreateSportAsync(s, Req("X", 0, 5), default)).Kind);
        Assert.Equal(ResultKind.Invalid, (await svc.CreateSportAsync(s, Req("Ok", 8, 4), default)).Kind);
        Assert.Equal(ResultKind.Invalid, (await svc.CreateSportAsync(s, Req("Ok", 1, 99), default)).Kind);
        Assert.True((await svc.CreateSportAsync(s, Req(), default)).IsOk);
        Assert.Equal("sport.duplicate", (await svc.CreateSportAsync(s, Req("volleyball"), default)).Code);
    }

    [Fact]
    public async Task Roster_limits_are_frozen_once_teams_exist_but_other_edits_are_fine()
    {
        var st = new FakeCatalogStore(); var svc = new CatalogService(st, new FakeAudit()); var s = A(UserRole.Scorer);
        var id = (await svc.CreateSportAsync(s, Req(), default)).Value; st.Sports[id] = st.Sports[id] with { TeamCount = 3, TournamentCount = 1 };
        Assert.Equal("sport.in_use", (await svc.UpdateSportAsync(s, id, Req("Volleyball", 5, 12), default)).Code);
        Assert.True((await svc.UpdateSportAsync(s, id, new("Volleyball", "New text", 6, 12, false), default)).IsOk);   // deactivate + describe are fine
        Assert.Equal(ResultKind.NotFound, (await svc.UpdateSportAsync(s, Guid.NewGuid(), Req(), default)).Kind);
    }

    [Fact]
    public async Task A_sport_with_tournaments_cannot_be_deleted_and_the_message_says_to_deactivate()
    {
        var st = new FakeCatalogStore(); var audit = new FakeAudit(); var svc = new CatalogService(st, audit); var s = A(UserRole.Scorer);
        var id = (await svc.CreateSportAsync(s, Req(), default)).Value; st.Sports[id] = st.Sports[id] with { TournamentCount = 1 };
        var r = await svc.DeleteSportAsync(s, id, default); Assert.Equal("sport.in_use", r.Code); Assert.Contains("Deactivate", r.Message);
        st.Sports[id] = st.Sports[id] with { TournamentCount = 0 };
        Assert.True((await svc.DeleteSportAsync(s, id, default)).IsOk); Assert.Contains(audit.Entries, e => e.Action == "ops.sport.deleted");
    }

    [Fact]
    public async Task Only_unused_draft_tournaments_can_be_deleted()
    {
        var st = new FakeCatalogStore { DraftId = Guid.NewGuid() }; var svc = new CatalogService(st, new FakeAudit()); var s = A(UserRole.Scorer);
        st.DraftUsed = true; Assert.Equal("tournament.in_use", (await svc.DeleteDraftTournamentAsync(s, st.DraftId!.Value, default)).Code);
        st.DraftUsed = false; Assert.True((await svc.DeleteDraftTournamentAsync(s, st.DraftId!.Value, default)).IsOk);
        Assert.Equal(ResultKind.NotFound, (await svc.DeleteDraftTournamentAsync(s, Guid.NewGuid(), default)).Kind);
    }
}

public class EmailPolicyTests
{
    [Fact]
    public void Failed_emails_retry_with_growing_delays_then_give_up()
    {
        var now = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
        Assert.Equal(now.AddMinutes(1), EmailRetryPolicy.NextAttempt(0, now));
        Assert.Equal(now.AddMinutes(5), EmailRetryPolicy.NextAttempt(1, now));
        Assert.Equal(now.AddHours(6), EmailRetryPolicy.NextAttempt(4, now));
        Assert.Null(EmailRetryPolicy.NextAttempt(5, now));
        Assert.Null(EmailRetryPolicy.NextAttempt(-1, now));
        Assert.Equal(6, EmailRetryPolicy.MaxAttempts);
    }

    [Fact]
    public void Subjects_cannot_inject_extra_mail_headers()
    {
        var (subject, text) = EmailRetryPolicy.Render("Match scheduled\r\nBcc: attacker@evil.com", "Court 1");
        Assert.False(subject.Contains('\n') || subject.Contains('\r'));
        Assert.Contains("Court 1", text);
        Assert.Contains("SportsWeek update", EmailRetryPolicy.Render(null, null).Subject);
    }
}

public class MultiRoleTests
{
    private static readonly RoleProvisioner P = new(["me@gmail.com", "boss@gmail.com"], ["me@gmail.com", "ops@gmail.com"], ["me@gmail.com"]);

    [Fact]
    public void One_address_can_hold_several_roles_highest_first_and_ordinary_users_stay_captain()
    {
        Assert.Equal([UserRole.Admin, UserRole.Scorer, UserRole.Stakeholder], P.ResolveAll("Me@Gmail.com").Select(a => a.Role).ToArray());
        Assert.Equal(UserRole.Admin, P.Resolve("me@gmail.com").Role);
        Assert.Equal([UserRole.Scorer], P.ResolveAll("ops@gmail.com").Select(a => a.Role).ToArray());
        Assert.Equal([UserRole.Captain], P.ResolveAll("student@gmail.com").Select(a => a.Role).ToArray());
        Assert.Equal(["me@gmail.com"], P.AddressesInMultipleLists().ToArray());
    }

    [Theory]
    [InlineData("Scorer", UserRole.Scorer)] [InlineData("scorer", UserRole.Scorer)] [InlineData(" Admin ", UserRole.Admin)] [InlineData(null, UserRole.Admin)] [InlineData("", UserRole.Admin)]
    public void A_client_may_choose_between_roles_the_server_allows(string? requested, UserRole expected) =>
        Assert.Equal(expected, ActiveRole.Choose([UserRole.Admin, UserRole.Scorer], requested, UserRole.Admin));

    [Theory]
    [InlineData("Admin")] [InlineData("Scorer")] [InlineData("Stakeholder")] [InlineData("999")] [InlineData("Captain; DROP")] [InlineData("0")]
    public void A_client_can_never_claim_a_role_it_was_not_granted(string requested) =>
        Assert.Equal(UserRole.Captain, ActiveRole.Choose([UserRole.Captain], requested, UserRole.Captain));   // an ordinary user asking for Admin/Scorer stays Captain

    [Fact]
    public async Task Provisioning_reports_every_allowed_role_and_unverified_emails_get_captain_only()
    {
        var store = new FakeProfileStore(); var svc = new IdentityProvisioningService(P, new EmailDomainPolicy(["gmail.com"]), store, new FakeAudit());
        var ok = await svc.ProvisionAsync(new(Guid.NewGuid(), "me@gmail.com", true, "Me", null, "g"), null, null, default);
        Assert.Equal([UserRole.Admin, UserRole.Scorer, UserRole.Stakeholder], ok.AllowedRoles!.ToArray()); Assert.Equal(UserRole.Admin, store.Last!.Role);
        var unverified = await svc.ProvisionAsync(new(Guid.NewGuid(), "me@gmail.com", false, "Me", null, "g"), null, null, default);
        Assert.Equal([UserRole.Captain], unverified.AllowedRoles!.ToArray());   // spoofed/unverified email cannot unlock any elevated role, so it cannot switch to one either
    }

    [Fact]
    public async Task Insights_are_for_stakeholders_and_admins_only_and_contain_no_personal_data()
    {
        var svc = new InsightsService(new FakeAdminStore());
        Actor A(UserRole r) => new(Guid.NewGuid(), "x@gmail.com", r, true, null, "c");
        Assert.True((await svc.GetAsync(A(UserRole.Stakeholder), default)).IsOk); Assert.True((await svc.GetAsync(A(UserRole.Admin), default)).IsOk);
        Assert.Equal(ResultKind.Forbidden, (await svc.GetAsync(A(UserRole.Captain), default)).Kind); Assert.Equal(ResultKind.Forbidden, (await svc.GetAsync(A(UserRole.Scorer), default)).Kind);
        // exact whitelist: adding a field to the stakeholder view must be a deliberate, reviewed change
        Assert.Equal(["ApprovedTeams", "GeneratedAtUtc", "ParticipantsByDepartment", "PendingTeams", "RegistrationsPerDay", "TotalParticipants", "TotalTeams", "TotalTournaments"],
            typeof(InsightsDto).GetProperties().Select(p => p.Name).OrderBy(n => n).ToArray());
    }
}

/// <summary>The project owner's actual allowlists (backend/Api/appsettings.Development.json) — what each account becomes after Google sign-in.</summary>
public class OwnerConfigurationTests
{
    private static readonly RoleProvisioner P = new(["alihaiderabc43@gmail.com"], ["mifaafc1212@gmail.com"], []);
    private static async Task<UserRole> SignInAsync(string email, bool verified = true)
    {
        var svc = new IdentityProvisioningService(P, new EmailDomainPolicy(["gmail.com", "googlemail.com"]), new FakeProfileStore(), new FakeAudit());
        var r = await svc.ProvisionAsync(new(Guid.NewGuid(), email, verified, "Name", null, "g-1"), null, null, default);
        Assert.Equal(ProvisionOutcome.Ok, r.Outcome); return r.Profile!.Role;
    }

    [Fact] public async Task Ali_is_admin_and_Mifaa_is_scorer_and_any_other_gmail_is_a_captain()
    {
        Assert.Equal(UserRole.Admin, await SignInAsync("alihaiderabc43@gmail.com"));
        Assert.Equal(UserRole.Scorer, await SignInAsync("mifaafc1212@gmail.com"));
        Assert.Equal(UserRole.Captain, await SignInAsync("thirdaccount@gmail.com"));
    }

    [Theory] [InlineData("AliHaiderABC43@Gmail.com")] [InlineData("ali.haider.abc43@gmail.com")] [InlineData("alihaiderabc43+test@gmail.com")] [InlineData("alihaiderabc43@googlemail.com")]
    public async Task Case_dots_plus_tags_and_googlemail_are_the_same_real_mailbox_so_the_same_role(string variant) =>
        Assert.Equal(UserRole.Admin, await SignInAsync(variant));

    [Fact] public async Task A_lookalike_or_unverified_address_never_gets_an_elevated_role()
    {
        Assert.Equal(UserRole.Captain, await SignInAsync("alihaiderabc44@gmail.com"));
        Assert.Equal(UserRole.Captain, await SignInAsync("alihaiderabc43@gmail.com", verified: false));
        Assert.Equal(UserRole.Captain, await SignInAsync("mifaafc1212@gmail.com", verified: false));
    }

    [Fact] public async Task A_non_gmail_lookalike_is_rejected_outright()
    {
        var svc = new IdentityProvisioningService(P, new EmailDomainPolicy(["gmail.com", "googlemail.com"]), new FakeProfileStore(), new FakeAudit());
        var r = await svc.ProvisionAsync(new(Guid.NewGuid(), "alihaiderabc43@outlook.com", true, "N", null, "g"), null, null, default);
        Assert.Equal(ProvisionOutcome.DomainNotAllowed, r.Outcome);
    }

    [Fact] public async Task Admin_and_scorer_are_different_people_so_nobody_both_runs_and_audits_the_event() =>
        Assert.Empty(P.AddressesInMultipleLists());
}
