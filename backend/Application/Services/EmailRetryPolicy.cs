namespace SportsWeek.Application.Services;

/// <summary>Exponential-ish backoff for failed emails. Returns null when the message should be given up on.</summary>
public static class EmailRetryPolicy
{
    private static readonly TimeSpan[] Delays = [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(30), TimeSpan.FromHours(2), TimeSpan.FromHours(6)];
    public static int MaxAttempts => Delays.Length + 1;

    /// <param name="retryCountSoFar">Failed attempts already made (0 on the first failure).</param>
    public static DateTime? NextAttempt(int retryCountSoFar, DateTime nowUtc) =>
        retryCountSoFar < 0 || retryCountSoFar >= Delays.Length ? null : nowUtc + Delays[retryCountSoFar];

    /// <summary>Subject/body for the plain-text email. Titles are already plain text; newlines are stripped from the subject (header injection).</summary>
    public static (string Subject, string Text) Render(string? title, string? body) =>
        (string.Concat((title ?? "SportsWeek update").Where(c => c is not ('\r' or '\n'))).Trim(),
         $"{body}\n\n— SportsWeek / Bahria University. You receive this because you registered a team. Open the app to see details.".TrimStart());
}
