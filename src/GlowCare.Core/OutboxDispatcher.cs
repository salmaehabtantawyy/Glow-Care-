using Microsoft.Extensions.Logging;

namespace GlowCare.Core;

public sealed class OutboxDispatcher(IGlowCareData data, IEmailSender sender, TimeProvider clock, ILogger<OutboxDispatcher> log)
{
    public async Task DispatchAsync(CancellationToken ct = default)
    {
        foreach (var email in await data.ListDueEmailsAsync(clock.GetUtcNow(), 20, ct))
        {
            try
            {
                await sender.SendAsync(email, ct);
                email.SentAt = clock.GetUtcNow();
                email.Body = ""; // Bodies can contain verification links; do not keep them.
                email.LastError = null;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                email.Attempts++;
                email.NextAttemptAt = clock.GetUtcNow().AddMinutes(Math.Min(60, Math.Pow(2, Math.Min(email.Attempts, 6))));
                email.LastError = ex.GetType().Name;
                log.LogError(ex, "Email {EmailId} failed (attempt {Attempt})", email.Id, email.Attempts);
            }
            // At-least-once delivery: saved one by one so a crash repeats at most one message.
            await data.SaveAsync(ct);
        }
    }
}
