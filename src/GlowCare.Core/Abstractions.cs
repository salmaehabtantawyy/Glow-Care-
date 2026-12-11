namespace GlowCare.Core;

/// <summary>Unit of work. Entities returned or added are persisted together by SaveAsync.</summary>
public interface IGlowCareData
{
    Task<Account?> FindByIdAsync(Guid id, CancellationToken ct = default);
    Task<Account?> FindByEmailAsync(string normalizedEmail, CancellationToken ct = default);
    Task<Account?> FindByVerificationHashAsync(string tokenHash, CancellationToken ct = default);
    /// <summary>Email-verified store owners and couriers awaiting a decision, oldest first.</summary>
    Task<IReadOnlyList<Account>> ListPendingApprovalsAsync(CancellationToken ct = default);
    Task<IReadOnlyList<Account>> ListApprovedStoreOwnersAsync(CancellationToken ct = default);
    Task<IReadOnlyList<Account>> ListApprovedDeliveryPersonnelAsync(CancellationToken ct = default);
    Task<IReadOnlyList<Account>> ListAccountsAsync(Role? role = null, CancellationToken ct = default);
    Task<IReadOnlyList<OutboxEmail>> ListDueEmailsAsync(DateTimeOffset now, int take, CancellationToken ct = default);
    void Add(Account account);
    void Add(OutboxEmail email);
    /// <exception cref="DuplicateEmailException" />
    /// <exception cref="ConcurrencyException" />
    Task SaveAsync(CancellationToken ct = default);
}

public interface IMarketplaceData
{
    Task<MarketplaceProduct?> FindProductAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<MarketplaceProduct>> ListProductsAsync(Guid? storeOwnerId = null, CancellationToken ct = default);
    Task<MarketplaceOrder?> FindOrderAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<MarketplaceOrder>> ListOrdersAsync(Guid? customerId = null, Guid? storeOwnerId = null, Guid? deliveryPersonnelId = null, bool unassignedOnly = false, CancellationToken ct = default);
    Task<IReadOnlyList<OrderChatMessage>> ListChatMessagesAsync(Guid orderId, CancellationToken ct = default);
    Task<IReadOnlyList<DeliveryReview>> ListDeliveryReviewsAsync(Guid deliveryPersonnelId, CancellationToken ct = default);
    Task<IReadOnlyList<ProductReview>> ListProductReviewsAsync(Guid productId, CancellationToken ct = default);
    Task<IReadOnlyList<StoreReview>> ListStoreReviewsAsync(Guid storeOwnerId, CancellationToken ct = default);
    Task<IReadOnlyList<MarketplaceComplaint>> ListComplaintsAsync(CancellationToken ct = default);
    Task<MarketplaceComplaint?> FindComplaintAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<StoreAlert>> ListStoreAlertsAsync(Guid storeOwnerId, CancellationToken ct = default);
    Task<IReadOnlyList<MarketplaceAlternativeProposal>> ListAlternativeProposalsAsync(Guid? orderId = null, Guid? customerId = null, Guid? storeOwnerId = null, CancellationToken ct = default);
    Task<MarketplaceAlternativeProposal?> FindAlternativeProposalAsync(Guid id, CancellationToken ct = default);
    void Add(MarketplaceProduct product);
    void Add(MarketplaceOrder order);
    void Add(OrderChatMessage message);
    void Add(DeliveryReview review);
    void Add(ProductReview review);
    void Add(StoreReview review);
    void Add(MarketplaceComplaint complaint);
    void Add(StoreAlert alert);
    void Add(MarketplaceAlternativeProposal proposal);
    Task SaveAsync(CancellationToken ct = default);
}

public sealed class DuplicateEmailException : Exception;
public sealed class ConcurrencyException : Exception;
public sealed class StockUnavailableException : Exception;

public interface IDocumentStorage
{
    Task<string> SaveAsync(byte[] content, CancellationToken ct = default);
    Task<byte[]> ReadAsync(string key, CancellationToken ct = default);
    Task DeleteAsync(string key, CancellationToken ct = default);
}

public interface IEmailSender
{
    Task SendAsync(OutboxEmail email, CancellationToken ct = default);
}
