namespace GlowCare.Core;

public enum Role { Customer, StoreOwner, DeliveryPersonnel, Administrator }

public enum ApprovalStatus { NotRequired, Pending, Approved, Rejected }

public enum DocumentType { CommercialRegisterOrTaxCard, StorePhoto, SellingLicense, NationalId, NationalIdFront, NationalIdBack }

public sealed class Account
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Name { get; set; }
    /// <summary>Stored trimmed and lower-cased; unique.</summary>
    public required string Email { get; set; }
    public string PasswordHash { get; set; } = "";
    public Role Role { get; set; }
    public string Language { get; set; } = "en";
    public bool EmailVerified { get; set; }
    public ApprovalStatus Approval { get; set; }
    public string? RejectionReason { get; set; }
    public Guid? DecidedBy { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string? VerificationTokenHash { get; set; }
    public DateTimeOffset? VerificationExpiresAt { get; set; }
    public bool IsSuspended { get; set; }
    public string? SuspensionReason { get; set; }
    public DateTimeOffset? SuspendedAt { get; set; }
    public Guid? SuspendedBy { get; set; }
    public DateTimeOffset? ReactivatedAt { get; set; }
    public Guid? ReactivatedBy { get; set; }

    // Store owner registration
    public string? StoreName { get; set; }
    public decimal DefaultDeliveryFee { get; set; } = 25m;
    public int DefaultDeliveryTimeMinutes { get; set; } = 60;
    public List<StoreAreaDeliveryFee> DeliveryFees { get; set; } = [];

    // Delivery personnel registration
    public string? WorkingArea { get; set; }
    public string? DeliveryAddress { get; set; }
    public bool CanDeliverNationwide { get; set; }
    public string? VehicleDetails { get; set; }

    public List<AccountDocument> Documents { get; set; } = [];

    /// <summary>Optimistic concurrency token.</summary>
    public Guid Version { get; set; } = Guid.NewGuid();

    public bool RequiresApproval => Role is Role.StoreOwner or Role.DeliveryPersonnel;

    /// <summary>True when the user may carry out the operations of their role.</summary>
    public bool CanOperate => EmailVerified && !IsSuspended
        && (!RequiresApproval || Approval == ApprovalStatus.Approved)
        && !Documents.Any(d => d.ExpiresAt.HasValue && d.ExpiresAt.Value <= DateTimeOffset.UtcNow);
}

public sealed class StoreAreaDeliveryFee
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid StoreOwnerId { get; set; }
    public required string AreaCode { get; set; }
    public decimal Fee { get; set; }
    public int EstimatedDeliveryMinutes { get; set; }
    public Guid Version { get; set; } = Guid.NewGuid();
}

public sealed class AccountDocument
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid AccountId { get; set; }
    public DocumentType Type { get; set; }
    public required string FileName { get; set; }
    public required string ContentType { get; set; }
    public required string StorageKey { get; set; }
    public long Size { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }
}

/// <summary>Email saved in the same transaction as the change that caused it, then sent with retries.</summary>
public sealed class OutboxEmail
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string To { get; set; }
    public required string Subject { get; set; }
    public required string Body { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? SentAt { get; set; }
    public int Attempts { get; set; }
    public DateTimeOffset NextAttemptAt { get; set; }
    public string? LastError { get; set; }
}
