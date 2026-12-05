using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Mail;
using SportsWeek.Application.Abstractions;

namespace SportsWeek.Infrastructure.Email;

public sealed record EmailOptions(string Provider, string From, string? ResendApiKey, string? SmtpHost, int SmtpPort, string? SmtpUser, string? SmtpPassword);

/// <summary>Returns null on success or a short, redacted reason on failure (never a stack trace, URL with keys, or provider body).</summary>
public interface IEmailSender { Task<string?> SendAsync(string to, string subject, string text, CancellationToken ct); }

public sealed class ResendEmailSender : IEmailSender
{
    private readonly HttpClient _http; private readonly EmailOptions _o;
    public ResendEmailSender(HttpClient http, EmailOptions o) { _http = http; _o = o; }

    public async Task<string?> SendAsync(string to, string subject, string text, CancellationToken ct)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, "https://api.resend.com/emails") { Content = JsonContent.Create(new { from = _o.From, to = new[] { to }, subject, text }) };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _o.ResendApiKey);
            using var res = await _http.SendAsync(req, ct);
            return res.IsSuccessStatusCode ? null : $"provider_http_{(int)res.StatusCode}";
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { return "provider_unreachable"; }
    }
}

public sealed class SmtpEmailSender : IEmailSender
{
    private readonly EmailOptions _o;
    public SmtpEmailSender(EmailOptions o) => _o = o;

    public async Task<string?> SendAsync(string to, string subject, string text, CancellationToken ct)
    {
        try
        {
            using var client = new SmtpClient(_o.SmtpHost, _o.SmtpPort) { EnableSsl = true, Credentials = new NetworkCredential(_o.SmtpUser, _o.SmtpPassword) };
            using var msg = new MailMessage(_o.From, to, subject, text);
            await client.SendMailAsync(msg, ct);
            return null;
        }
        catch (Exception ex) when (ex is SmtpException or InvalidOperationException or FormatException) { return "smtp_error"; }
    }
}
