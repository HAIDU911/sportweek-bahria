using SportsWeek.Application.Services;
using SportsWeek.Infrastructure.Data;
using SportsWeek.Infrastructure.Email;

namespace SportsWeek.Api;

/// <summary>Sends queued emails every 30 s. Only registered when an email provider is configured.</summary>
public sealed class EmailOutboxWorker : BackgroundService
{
    private readonly EmailOutboxStore _store; private readonly IEmailSender _sender; private readonly ILogger<EmailOutboxWorker> _log;
    public EmailOutboxWorker(EmailOutboxStore store, IEmailSender sender, ILogger<EmailOutboxWorker> log) { _store = store; _sender = sender; _log = log; }

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                var n = await _store.ProcessDueAsync(async m =>
                {
                    var (subject, text) = EmailRetryPolicy.Render(m.Title, m.Body);
                    return await _sender.SendAsync(m.ToEmail, subject, text, stop);
                }, EmailRetryPolicy.NextAttempt, 20, stop);
                if (n > 0) _log.LogInformation("Email outbox processed {Count} message(s)", n);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { _log.LogError(ex, "Email outbox cycle failed"); }   // never crash the host
            await Task.Delay(TimeSpan.FromSeconds(30), stop).ContinueWith(_ => { });
        }
    }
}
