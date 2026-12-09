using Microsoft.Extensions.Logging;

namespace GlowCare.Core;

/// <summary>Use case 21: approve or reject registrations.</summary>
public sealed class ApprovalService(IGlowCareData data, TimeProvider clock, ILogger<ApprovalService> log)
{
    public Task<Result<Account>> ApproveAsync(Guid adminId, Guid accountId, CancellationToken ct = default) =>
        DecideAsync(adminId, accountId, ApprovalStatus.Approved, null, ct);

    public Task<Result<Account>> RejectAsync(Guid adminId, Guid accountId, string? reason, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(reason)) return Task.FromResult(Result<Account>.Fail("reason", "required"));
        if (reason.Trim().Length > 2000) return Task.FromResult(Result<Account>.Fail("reason", "too_long"));
        return DecideAsync(adminId, accountId, ApprovalStatus.Rejected, reason.Trim(), ct);
    }

    private async Task<Result<Account>> DecideAsync(Guid adminId, Guid accountId, ApprovalStatus decision, string? reason, CancellationToken ct)
    {
        var admin = await data.FindByIdAsync(adminId, ct);
        if (admin is not { Role: Role.Administrator, CanOperate: true }) return Result<Account>.Fail("", "forbidden");

        var account = await data.FindByIdAsync(accountId, ct);
        if (account is null || !account.RequiresApproval) return Result<Account>.Fail("", "not_found");
        if (!account.EmailVerified) return Result<Account>.Fail("", "email_not_verified");
        if (account.Approval != ApprovalStatus.Pending) return Result<Account>.Fail("", "already_decided");

        var now = clock.GetUtcNow();
        account.Approval = decision;
        account.RejectionReason = reason;
        account.DecidedBy = adminId;
        account.DecidedAt = now;
        account.Version = Guid.NewGuid();
        data.Add(decision == ApprovalStatus.Approved ? Emails.Approved(account, now) : Emails.Rejected(account, reason!, now));
        try { await data.SaveAsync(ct); }
        catch (ConcurrencyException) { return Result<Account>.Fail("", "already_decided"); }

        log.LogInformation("Account {AccountId} {Decision} by {AdminId}", account.Id, decision, adminId);
        return Result<Account>.Success(account);
    }
}
