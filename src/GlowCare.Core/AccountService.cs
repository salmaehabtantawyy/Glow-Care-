using System.Net.Mail;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GlowCare.Core;

public sealed record Credentials(string? Name, string? Email, string? Password, string? Language);

public sealed record Upload(DocumentType Type, string FileName, byte[] Content);

/// <summary>Use cases 1 (register and verify), 2 (log in), 14 (register store) and 17 (register delivery personnel).</summary>
public sealed class AccountService(
    IGlowCareData data,
    IDocumentStorage storage,
    IOptions<GlowCareOptions> options,
    TimeProvider clock,
    ILogger<AccountService> log)
{
    private const int MaxPasswordLength = 128;
    private GlowCareOptions Options => options.Value;

    public Task<Result<Account>> RegisterCustomerAsync(Credentials c, CancellationToken ct = default) =>
        RegisterAsync(c, Role.Customer, [], [], _ => { }, ct);

    public Task<Result<Account>> RegisterStoreAsync(Credentials c, string? storeName, IReadOnlyList<Upload> uploads, CancellationToken ct = default)
    {
        var errors = new List<Error>();
        RequireText(errors, "storeName", storeName, 200);
        DocumentType[] required = [DocumentType.CommercialRegisterOrTaxCard, DocumentType.StorePhoto, DocumentType.SellingLicense];
        CheckUploads(errors, uploads, required);
        return RegisterAsync(c, Role.StoreOwner, uploads, errors, a => a.StoreName = storeName!.Trim(), ct);
    }

    public Task<Result<Account>> RegisterCourierAsync(Credentials c, string? workingArea, string? deliveryAddress, string? vehicleDetails, bool canDeliverNationwide, IReadOnlyList<Upload> uploads, CancellationToken ct = default)
    {
        var errors = new List<Error>();
        if (!canDeliverNationwide && !Options.Areas.Any(a => a.Code == workingArea)) errors.Add(new("workingArea", "invalid_area"));
        RequireText(errors, "deliveryAddress", deliveryAddress, 1000);
        RequireText(errors, "vehicleDetails", vehicleDetails, 1000);
        CheckUploads(errors, uploads, [DocumentType.NationalIdFront, DocumentType.NationalIdBack]);
        return RegisterAsync(c, Role.DeliveryPersonnel, uploads, errors, a =>
        {
            a.WorkingArea = workingArea;
            a.DeliveryAddress = deliveryAddress!.Trim();
            a.CanDeliverNationwide = canDeliverNationwide;
            a.VehicleDetails = vehicleDetails!.Trim();
        }, ct);
    }

    public async Task<Result<bool>> VerifyEmailAsync(string? token, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(token)) return Result<bool>.Fail("token", "invalid_link");
        var account = await data.FindByVerificationHashAsync(Tokens.Hash(token), ct);
        if (account is null) return Result<bool>.Fail("token", "invalid_link");
        // The hash is kept after use so that opening the same link twice is harmless.
        if (account.EmailVerified) return Result<bool>.Success(true);
        if (account.VerificationExpiresAt < clock.GetUtcNow()) return Result<bool>.Fail("token", "expired_link");

        account.EmailVerified = true;
        account.Version = Guid.NewGuid();
        await data.SaveAsync(ct);
        log.LogInformation("Email verified for account {AccountId}", account.Id);
        return Result<bool>.Success(true);
    }

    /// <summary>Always succeeds from the caller's point of view.</summary>
    public async Task ResendVerificationAsync(string? email, CancellationToken ct = default)
    {
        var account = await data.FindByEmailAsync(Normalize(email), ct);
        if (account is null || account.EmailVerified) return;
        QueueVerification(account);
        account.Version = Guid.NewGuid();
        await data.SaveAsync(ct);
    }

    public async Task<Result<Account>> LogInAsync(string? email, string? password, CancellationToken ct = default)
    {
        var account = await data.FindByEmailAsync(Normalize(email), ct);
        if (account is null || string.IsNullOrEmpty(password) || password.Length > MaxPasswordLength || !Passwords.Verify(account, password))
        {
            log.LogWarning("Failed login attempt");
            return Result<Account>.Fail("", "invalid_credentials");
        }
        if (!account.EmailVerified) return Result<Account>.Fail("", "email_not_verified");
        if (account.IsSuspended) return Result<Account>.Fail("", "account_suspended");
        var expiredDocument = account.Documents.FirstOrDefault(d => d.ExpiresAt.HasValue && d.ExpiresAt.Value <= clock.GetUtcNow());
        if (expiredDocument is not null)
        {
            account.IsSuspended = true;
            account.SuspensionReason = "Required document expired";
            account.SuspendedAt = clock.GetUtcNow();
            account.Version = Guid.NewGuid();
            await data.SaveAsync(ct);
            return Result<Account>.Fail("", "account_suspended");
        }
        // Pending or rejected store owners and couriers may sign in to see their status; CanOperate stays false.
        return Result<Account>.Success(account);
    }

    /// <summary>Creates the first administrator from deployment configuration, if absent.</summary>
    public async Task EnsureAdministratorAsync(string email, string password, CancellationToken ct = default)
    {
        var normalized = Normalize(email);
        if (await data.FindByEmailAsync(normalized, ct) is not null) return;
        var admin = new Account { Name = "Administrator", Email = normalized, Role = Role.Administrator, EmailVerified = true, CreatedAt = clock.GetUtcNow() };
        admin.PasswordHash = Passwords.Hash(admin, password);
        data.Add(admin);
        await data.SaveAsync(ct);
        log.LogInformation("Initial administrator created");
    }

    public async Task EnsureDemoRegistrationsAsync(CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var demoAccounts = new[]
        {
            (Account: new Account
            {
                Name = "Demo Customer",
                Email = "customer.demo@glowcare.test",
                Role = Role.Customer,
                EmailVerified = true,
                Approval = ApprovalStatus.NotRequired,
                CreatedAt = now.AddDays(-3),
            }, Password: "GlowCareDemo123!"),
            (Account: new Account
            {
                Name = "Maya Hassan",
                Email = "demo.store@glowcare.test",
                Role = Role.StoreOwner,
                StoreName = "Rose & Root",
                EmailVerified = true,
                Approval = ApprovalStatus.Approved,
                CreatedAt = now.AddDays(-2),
            }, Password: "GlowCareStoreDemo123!"),
            (Account: new Account
            {
                Name = "Lina Farouk",
                Email = "demo.olive@glowcare.test",
                Role = Role.StoreOwner,
                StoreName = "Olive Bloom",
                EmailVerified = true,
                Approval = ApprovalStatus.Approved,
                CreatedAt = now.AddDays(-2),
            }, Password: "GlowCareStoreDemo123!"),
            (Account: new Account
            {
                Name = "Nour Samir",
                Email = "demo.petal@glowcare.test",
                Role = Role.StoreOwner,
                StoreName = "Petal Beauty",
                EmailVerified = true,
                Approval = ApprovalStatus.Approved,
                CreatedAt = now.AddDays(-2),
            }, Password: "GlowCareStoreDemo123!"),
            (Account: new Account
            {
                Name = "Demo Delivery Applicant",
                Email = "demo.delivery@glowcare.test",
                Role = Role.DeliveryPersonnel,
                WorkingArea = Options.Areas.FirstOrDefault()?.Code,
                DeliveryAddress = "Demo courier address",
                VehicleDetails = "Bicycle - demo registration",
                EmailVerified = true,
                Approval = ApprovalStatus.Approved,
                CreatedAt = now.AddDays(-1),
            }, Password: "GlowCareDeliveryDemo123!"),
        };

        var changed = false;
        foreach (var demo in demoAccounts)
        {
            var existing = await data.FindByEmailAsync(demo.Account.Email, ct);
            if (existing is null)
            {
                demo.Account.PasswordHash = Passwords.Hash(demo.Account, demo.Password);
                data.Add(demo.Account);
                changed = true;
            }
            else if (existing.Role == demo.Account.Role)
            {
                var accountChanged = false;
                if (!Passwords.Verify(existing, demo.Password))
                {
                    existing.PasswordHash = Passwords.Hash(existing, demo.Password);
                    accountChanged = true;
                }
                if (existing.Approval != demo.Account.Approval)
                {
                    existing.Approval = demo.Account.Approval;
                    existing.RejectionReason = null;
                    accountChanged = true;
                }
                if (!existing.EmailVerified)
                {
                    existing.EmailVerified = true;
                    accountChanged = true;
                }
                if (existing.Name != demo.Account.Name)
                {
                    existing.Name = demo.Account.Name;
                    accountChanged = true;
                }
                if (existing.StoreName != demo.Account.StoreName)
                {
                    existing.StoreName = demo.Account.StoreName;
                    accountChanged = true;
                }
                if (existing.WorkingArea != demo.Account.WorkingArea)
                {
                    existing.WorkingArea = demo.Account.WorkingArea;
                    accountChanged = true;
                }
                if (existing.DeliveryAddress != demo.Account.DeliveryAddress)
                {
                    existing.DeliveryAddress = demo.Account.DeliveryAddress;
                    accountChanged = true;
                }
                if (existing.CanDeliverNationwide != demo.Account.CanDeliverNationwide)
                {
                    existing.CanDeliverNationwide = demo.Account.CanDeliverNationwide;
                    accountChanged = true;
                }
                if (accountChanged)
                {
                    existing.Version = Guid.NewGuid();
                    changed = true;
                }
            }
        }

        if (changed)
        {
            await data.SaveAsync(ct);
            log.LogInformation("Development demo registrations prepared");
        }
    }

    private async Task<Result<Account>> RegisterAsync(
        Credentials c, Role role, IReadOnlyList<Upload> uploads, List<Error> errors, Action<Account> fill, CancellationToken ct)
    {
        RequireText(errors, "name", c.Name, 200);
        var email = Normalize(c.Email);
        if (!IsEmail(email)) errors.Add(new("email", "invalid_email"));
        else if (await data.FindByEmailAsync(email, ct) is not null) errors.Add(new("email", "email_in_use"));
        if (c.Password is null || c.Password.Length < Options.MinPasswordLength) errors.Add(new("password", "password_too_short"));
        else if (c.Password.Length > MaxPasswordLength) errors.Add(new("password", "too_long"));
        if (errors.Count > 0) return new Result<Account>(null, errors);

        var account = new Account
        {
            Name = c.Name!.Trim(),
            Email = email,
            Role = role,
            Language = c.Language == "ar" ? "ar" : "en",
            CreatedAt = clock.GetUtcNow(),
        };
        account.PasswordHash = Passwords.Hash(account, c.Password!);
        account.Approval = account.RequiresApproval ? ApprovalStatus.Pending : ApprovalStatus.NotRequired;
        fill(account);

        var saved = new List<string>();
        try
        {
            foreach (var u in uploads)
            {
                var key = await storage.SaveAsync(u.Content, ct);
                saved.Add(key);
                account.Documents.Add(new AccountDocument
                {
                    AccountId = account.Id,
                    Type = u.Type,
                    FileName = SafeFileName(u.FileName),
                    ContentType = DetectContentType(u.Content)!,
                    StorageKey = key,
                    Size = u.Content.Length,
                });
            }
            data.Add(account);
            QueueVerification(account);
            await data.SaveAsync(ct);
        }
        catch (Exception ex)
        {
            foreach (var key in saved) await storage.DeleteAsync(key, CancellationToken.None);
            if (ex is DuplicateEmailException) return Result<Account>.Fail("email", "email_in_use");
            throw;
        }

        log.LogInformation("Registered account {AccountId} as {Role}", account.Id, role);
        return Result<Account>.Success(account);
    }

    private void QueueVerification(Account account)
    {
        var token = Tokens.Create();
        var now = clock.GetUtcNow();
        account.VerificationTokenHash = Tokens.Hash(token);
        account.VerificationExpiresAt = now.AddHours(Options.VerificationLinkHours);
        // The token sits in the URL fragment so it is not written to server access logs.
        var link = $"{Options.PublicBaseUrl.TrimEnd('/')}/verify#{token}";
        data.Add(Emails.Verification(account, link, now));
    }

    private void CheckUploads(List<Error> errors, IReadOnlyList<Upload> uploads, DocumentType[] required)
    {
        foreach (var type in required)
        {
            var count = uploads.Count(u => u.Type == type);
            if (count == 0) errors.Add(new(type.ToString(), "document_required"));
            if (count > Options.MaxFilesPerDocumentType) errors.Add(new(type.ToString(), "too_many_files"));
        }
        foreach (var u in uploads)
        {
            if (!required.Contains(u.Type)) errors.Add(new(u.Type.ToString(), "unexpected_document"));
            else if (u.Content.Length > Options.MaxDocumentBytes) errors.Add(new(u.Type.ToString(), "file_too_large"));
            else if (DetectContentType(u.Content) is null) errors.Add(new(u.Type.ToString(), "unsupported_file"));
        }
    }

    /// <summary>Decides the type from the file's leading bytes, not from what the browser claims.</summary>
    public static string? DetectContentType(ReadOnlySpan<byte> b)
    {
        if (b.StartsWith("%PDF-"u8)) return "application/pdf";
        if (b.StartsWith(new byte[] { 0xFF, 0xD8, 0xFF })) return "image/jpeg";
        if (b.StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A })) return "image/png";
        return null;
    }

    private static string SafeFileName(string name)
    {
        var n = Path.GetFileName(name.Replace('\\', '/'));
        n = new string(n.Where(ch => !char.IsControl(ch)).ToArray());
        if (n.Length > 150) n = n[^150..];
        return n.Length == 0 ? "document" : n;
    }

    private static void RequireText(List<Error> errors, string field, string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value)) errors.Add(new(field, "required"));
        else if (value.Trim().Length > max) errors.Add(new(field, "too_long"));
    }

    public static string Normalize(string? email) => (email ?? "").Trim().ToLowerInvariant();

    private static bool IsEmail(string email) =>
        email.Length <= 254 && MailAddress.TryCreate(email, out var m) && m.Address == email && m.Host.Contains('.');
}
