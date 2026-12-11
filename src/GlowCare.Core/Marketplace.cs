namespace GlowCare.Core;

public enum OrderStatus
{
    Confirmed,
    Preparing,
    ReadyForPickup,
    PickedUp,
    InTransit,
    Arrived,
    Delivered,
    Completed,
    DeliveryFailed,
    ReturnedToStore,
    Cancelled,
}

public enum DeliveryResolutionStatus { Pending, Rescheduled, ReturnedToStore, Refunded, Cancelled }

public sealed class MarketplaceProduct
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid StoreOwnerId { get; set; }
    public string Brand { get; set; } = "";
    public required string Name { get; set; }
    public required string NameAr { get; set; }
    public required string Category { get; set; }
    public required string CategoryAr { get; set; }
    public required string Description { get; set; }
    public required string DescriptionAr { get; set; }
    public decimal Price { get; set; }
    public int Quantity { get; set; }
    public int LowStockThreshold { get; set; }
    public DateTimeOffset? ExpiryDate { get; set; }
    public bool IsAvailable { get; set; } = true;
    public List<MarketplaceProductImage> Images { get; set; } = [];
    public Guid Version { get; set; } = Guid.NewGuid();
}

public sealed class MarketplaceProductImage
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProductId { get; set; }
    public required string StorageKey { get; set; }
    public required string ContentType { get; set; }
}

public sealed class MarketplaceOrder
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CustomerId { get; set; }
    public Guid StoreOwnerId { get; set; }
    public Guid? DeliveryPersonnelId { get; set; }
    public OrderStatus Status { get; set; } = OrderStatus.Confirmed;
    public required string DestinationAddress { get; set; }
    public required string DestinationArea { get; set; }
    public required string PhoneNumber { get; set; }
    public string? AdditionalPhoneNumber { get; set; }
    public string PaymentMethod { get; set; } = "CashOnDelivery";
    public decimal? DestinationLatitude { get; set; }
    public decimal? DestinationLongitude { get; set; }
    public decimal? CurrentLatitude { get; set; }
    public decimal? CurrentLongitude { get; set; }
    public DateTimeOffset? LocationUpdatedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? DeliveredAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public Guid? CancelledBy { get; set; }
    public DateTimeOffset? CancelledAt { get; set; }
    public string? CancellationReason { get; set; }
    public decimal? RefundAmount { get; set; }
    public string? DeliveryFeeResponsibility { get; set; }
    public string? DeliveryExceptionReason { get; set; }
    public DateTimeOffset? DeliveryExceptionAt { get; set; }
    public DateTimeOffset? ReturnToStoreAt { get; set; }
    public DeliveryResolutionStatus DeliveryResolutionStatus { get; set; } = DeliveryResolutionStatus.Pending;
    public string? DeliveryResolutionNote { get; set; }
    public DateTimeOffset? DeliveryResolutionAt { get; set; }
    public Guid? DeliveryResolutionBy { get; set; }
    public decimal DeliveryFee { get; set; }
    public int EstimatedDeliveryTimeMinutes { get; set; }
    public List<MarketplaceOrderItem> Items { get; set; } = [];
    public List<OrderStatusHistory> StatusHistory { get; set; } = [];
    public Guid Version { get; set; } = Guid.NewGuid();
}

public sealed class OrderStatusHistory
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrderId { get; set; }
    public OrderStatus Status { get; set; }
    public Guid? ChangedBy { get; set; }
    public required string Note { get; set; }
    public DateTimeOffset ChangedAt { get; set; }
    public Guid Version { get; set; } = Guid.NewGuid();
}

public sealed class MarketplaceOrderItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrderId { get; set; }
    public Guid ProductId { get; set; }
    public required string ProductName { get; set; }
    public decimal UnitPrice { get; set; }
    public int Quantity { get; set; }
}

public sealed class OrderChatMessage
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrderId { get; set; }
    public Guid SenderId { get; set; }
    public required string Message { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public enum StoreAlertType { NewOrder, AlternativeAccepted, AlternativeDeclined }

public sealed class StoreAlert
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid StoreOwnerId { get; set; }
    public Guid? OrderId { get; set; }
    public StoreAlertType Type { get; set; }
    public required string Message { get; set; }
    public bool IsRead { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid Version { get; set; } = Guid.NewGuid();
}

public enum AlternativeProposalStatus { Proposed, Accepted, Declined }

public sealed class MarketplaceAlternativeProposal
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrderId { get; set; }
    public Guid StoreOwnerId { get; set; }
    public Guid CustomerId { get; set; }
    public Guid UnavailableProductId { get; set; }
    public Guid AlternativeProductId { get; set; }
    public AlternativeProposalStatus Status { get; set; } = AlternativeProposalStatus.Proposed;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? RespondedAt { get; set; }
    public Guid Version { get; set; } = Guid.NewGuid();
}

public sealed class DeliveryReview
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrderId { get; set; }
    public Guid CustomerId { get; set; }
    public Guid DeliveryPersonnelId { get; set; }
    public int Rating { get; set; }
    public required string Comment { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class ProductReview
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrderId { get; set; }
    public Guid CustomerId { get; set; }
    public Guid StoreOwnerId { get; set; }
    public Guid ProductId { get; set; }
    public int Rating { get; set; }
    public required string Comment { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid Version { get; set; } = Guid.NewGuid();
}

public sealed class StoreReview
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrderId { get; set; }
    public Guid CustomerId { get; set; }
    public Guid StoreOwnerId { get; set; }
    public int Rating { get; set; }
    public required string Comment { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid Version { get; set; } = Guid.NewGuid();
}

public enum ComplaintType { Order, Product, Store, Delivery }

public enum ComplaintStatus { Open, InReview, Resolved, Rejected }

public sealed class MarketplaceComplaint
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CustomerId { get; set; }
    public Guid OrderId { get; set; }
    public Guid? ProductId { get; set; }
    public Guid? StoreOwnerId { get; set; }
    public Guid? DeliveryPersonnelId { get; set; }
    public ComplaintType Type { get; set; }
    public required string Subject { get; set; }
    public required string Message { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset TargetAt { get; set; }
    public ComplaintStatus Status { get; set; } = ComplaintStatus.Open;
    public string? Classification { get; set; }
    public string? AdminReply { get; set; }
    public string? Decision { get; set; }
    public decimal? RefundAmount { get; set; }
    public string? FeeResponsibility { get; set; }
    public string? DeliveryFeeResponsibility { get; set; }
    public DateTimeOffset? ResolvedAt { get; set; }
    public Guid? ResolvedBy { get; set; }
    public Guid Version { get; set; } = Guid.NewGuid();
}
