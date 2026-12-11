using System.Text.Json;

namespace GlowCare.Core;

/// <summary>
/// Development and test persistence only (single process). Production uses the SQL Server project.
/// </summary>
public sealed class JsonFileDatabase(string? path = null)
{
    internal sealed class State
    {
        public List<Account> Accounts { get; set; } = [];
        public List<OutboxEmail> Emails { get; set; } = [];
        public List<MarketplaceProduct> Products { get; set; } = [];
        public List<MarketplaceOrder> Orders { get; set; } = [];
        public List<OrderChatMessage> ChatMessages { get; set; } = [];
        public List<DeliveryReview> DeliveryReviews { get; set; } = [];
        public List<ProductReview> ProductReviews { get; set; } = [];
        public List<StoreReview> StoreReviews { get; set; } = [];
        public List<MarketplaceComplaint> Complaints { get; set; } = [];
        public List<StoreAlert> StoreAlerts { get; set; } = [];
        public List<MarketplaceAlternativeProposal> AlternativeProposals { get; set; } = [];
    }

    private readonly object _gate = new();
    private State _state = path is not null && File.Exists(path)
        ? JsonSerializer.Deserialize<State>(File.ReadAllText(path))!
        : new State();

    public IGlowCareData Open() => new Session(this);
    public IMarketplaceData OpenMarketplace() => new Session(this);

    private static T Clone<T>(T value) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value))!;

    private sealed class Session(JsonFileDatabase db) : IGlowCareData, IMarketplaceData
    {
        private readonly Dictionary<Guid, (Account Entity, Guid? Original)> _accounts = [];
        private readonly Dictionary<Guid, (OutboxEmail Entity, string? Original)> _emails = [];
        private readonly Dictionary<Guid, (MarketplaceProduct Entity, Guid? Original)> _products = [];
        private readonly Dictionary<Guid, (MarketplaceOrder Entity, Guid? Original)> _orders = [];
        private readonly Dictionary<Guid, OrderChatMessage> _chatMessages = [];
        private readonly Dictionary<Guid, DeliveryReview> _deliveryReviews = [];
        private readonly Dictionary<Guid, ProductReview> _productReviews = [];
        private readonly Dictionary<Guid, StoreReview> _storeReviews = [];
        private readonly Dictionary<Guid, (MarketplaceComplaint Entity, Guid? Original)> _complaints = [];
        private readonly Dictionary<Guid, (StoreAlert Entity, Guid? Original)> _storeAlerts = [];
        private readonly Dictionary<Guid, (MarketplaceAlternativeProposal Entity, Guid? Original)> _alternativeProposals = [];

        private Account? Find(Func<Account, bool> match)
        {
            lock (db._gate)
            {
                var found = db._state.Accounts.FirstOrDefault(match);
                return found is null ? null : Track(found);
            }
        }

        private Account Track(Account stored)
        {
            if (_accounts.TryGetValue(stored.Id, out var t)) return t.Entity;
            var copy = Clone(stored);
            _accounts[copy.Id] = (copy, copy.Version);
            return copy;
        }

        public Task<Account?> FindByIdAsync(Guid id, CancellationToken ct) => Task.FromResult(Find(a => a.Id == id));
        public Task<Account?> FindByEmailAsync(string email, CancellationToken ct) => Task.FromResult(Find(a => a.Email == email));
        public Task<Account?> FindByVerificationHashAsync(string hash, CancellationToken ct) => Task.FromResult(Find(a => a.VerificationTokenHash == hash));

        private MarketplaceProduct Track(MarketplaceProduct stored)
        {
            if (_products.TryGetValue(stored.Id, out var t)) return t.Entity;
            var copy = Clone(stored);
            _products[copy.Id] = (copy, copy.Version);
            return copy;
        }

        private MarketplaceOrder Track(MarketplaceOrder stored)
        {
            if (_orders.TryGetValue(stored.Id, out var t)) return t.Entity;
            var copy = Clone(stored);
            _orders[copy.Id] = (copy, copy.Version);
            return copy;
        }

        public Task<MarketplaceProduct?> FindProductAsync(Guid id, CancellationToken ct = default)
        {
            lock (db._gate)
            {
                var found = db._state.Products.FirstOrDefault(p => p.Id == id);
                return Task.FromResult(found is null ? null : Track(found));
            }
        }

        public Task<IReadOnlyList<MarketplaceProduct>> ListProductsAsync(Guid? storeOwnerId = null, CancellationToken ct = default)
        {
            lock (db._gate)
                return Task.FromResult<IReadOnlyList<MarketplaceProduct>>(db._state.Products
                    .Where(p => storeOwnerId is null || p.StoreOwnerId == storeOwnerId)
                    .Select(Track).ToList());
        }

        public Task<MarketplaceOrder?> FindOrderAsync(Guid id, CancellationToken ct = default)
        {
            lock (db._gate)
            {
                var found = db._state.Orders.FirstOrDefault(o => o.Id == id);
                return Task.FromResult(found is null ? null : Track(found));
            }
        }

        public Task<IReadOnlyList<MarketplaceOrder>> ListOrdersAsync(Guid? customerId = null, Guid? storeOwnerId = null, Guid? deliveryPersonnelId = null, bool unassignedOnly = false, CancellationToken ct = default)
        {
            lock (db._gate)
                return Task.FromResult<IReadOnlyList<MarketplaceOrder>>(db._state.Orders
                    .Where(o => customerId is null || o.CustomerId == customerId)
                    .Where(o => storeOwnerId is null || o.StoreOwnerId == storeOwnerId)
                    .Where(o => deliveryPersonnelId is null || o.DeliveryPersonnelId == deliveryPersonnelId)
                    .Where(o => !unassignedOnly || o.Status == OrderStatus.ReadyForPickup)
                    .OrderByDescending(o => o.CreatedAt).Select(Track).ToList());
        }

        public Task<IReadOnlyList<OrderChatMessage>> ListChatMessagesAsync(Guid orderId, CancellationToken ct = default)
        {
            lock (db._gate)
                return Task.FromResult<IReadOnlyList<OrderChatMessage>>(db._state.ChatMessages
                    .Where(m => m.OrderId == orderId).OrderBy(m => m.CreatedAt).Select(Clone).ToList());
        }

        public Task<IReadOnlyList<DeliveryReview>> ListDeliveryReviewsAsync(Guid deliveryPersonnelId, CancellationToken ct = default)
        {
            lock (db._gate)
                return Task.FromResult<IReadOnlyList<DeliveryReview>>(db._state.DeliveryReviews
                    .Where(r => r.DeliveryPersonnelId == deliveryPersonnelId).OrderByDescending(r => r.CreatedAt).Select(Clone).ToList());
        }

        public Task<IReadOnlyList<ProductReview>> ListProductReviewsAsync(Guid productId, CancellationToken ct = default)
        {
            lock (db._gate)
                return Task.FromResult<IReadOnlyList<ProductReview>>(db._state.ProductReviews
                    .Where(r => r.ProductId == productId).OrderByDescending(r => r.CreatedAt).Select(Clone).ToList());
        }

        public Task<IReadOnlyList<StoreReview>> ListStoreReviewsAsync(Guid storeOwnerId, CancellationToken ct = default)
        {
            lock (db._gate)
                return Task.FromResult<IReadOnlyList<StoreReview>>(db._state.StoreReviews
                    .Where(r => r.StoreOwnerId == storeOwnerId).OrderByDescending(r => r.CreatedAt).Select(Clone).ToList());
        }

        public Task<IReadOnlyList<MarketplaceComplaint>> ListComplaintsAsync(CancellationToken ct = default)
        {
            lock (db._gate)
                return Task.FromResult<IReadOnlyList<MarketplaceComplaint>>(db._state.Complaints
                    .OrderBy(c => c.TargetAt == default ? c.CreatedAt.AddHours(48) : c.TargetAt)
                    .ThenByDescending(c => c.CreatedAt).Select(Clone).ToList());
        }

        public Task<MarketplaceComplaint?> FindComplaintAsync(Guid id, CancellationToken ct = default)
        {
            lock (db._gate)
            {
                var found = db._state.Complaints.FirstOrDefault(c => c.Id == id);
                if (found is null) return Task.FromResult<MarketplaceComplaint?>(null);
                var copy = Clone(found);
                _complaints[copy.Id] = (copy, copy.Version);
                return Task.FromResult<MarketplaceComplaint?>(copy);
            }
        }

        public Task<IReadOnlyList<StoreAlert>> ListStoreAlertsAsync(Guid storeOwnerId, CancellationToken ct = default)
        {
            lock (db._gate)
                return Task.FromResult<IReadOnlyList<StoreAlert>>(db._state.StoreAlerts
                    .Where(a => a.StoreOwnerId == storeOwnerId)
                    .OrderByDescending(a => a.CreatedAt).Select(Clone).ToList());
        }

        public Task<IReadOnlyList<MarketplaceAlternativeProposal>> ListAlternativeProposalsAsync(
            Guid? orderId = null, Guid? customerId = null, Guid? storeOwnerId = null, CancellationToken ct = default)
        {
            lock (db._gate)
                return Task.FromResult<IReadOnlyList<MarketplaceAlternativeProposal>>(db._state.AlternativeProposals
                    .Where(p => orderId is null || p.OrderId == orderId)
                    .Where(p => customerId is null || p.CustomerId == customerId)
                    .Where(p => storeOwnerId is null || p.StoreOwnerId == storeOwnerId)
                    .OrderByDescending(p => p.CreatedAt).Select(Clone).ToList());
        }

        public Task<MarketplaceAlternativeProposal?> FindAlternativeProposalAsync(Guid id, CancellationToken ct = default)
        {
            lock (db._gate)
            {
                var found = db._state.AlternativeProposals.FirstOrDefault(p => p.Id == id);
                if (found is null) return Task.FromResult<MarketplaceAlternativeProposal?>(null);
                var copy = Clone(found);
                _alternativeProposals[copy.Id] = (copy, copy.Version);
                return Task.FromResult<MarketplaceAlternativeProposal?>(copy);
            }
        }

        public Task<IReadOnlyList<Account>> ListPendingApprovalsAsync(CancellationToken ct)
        {
            lock (db._gate)
                return Task.FromResult<IReadOnlyList<Account>>(db._state.Accounts
                    .Where(a => a.EmailVerified && a.Approval == ApprovalStatus.Pending)
                    .OrderBy(a => a.CreatedAt).Select(Track).ToList());
        }

        public Task<IReadOnlyList<Account>> ListApprovedStoreOwnersAsync(CancellationToken ct = default)
        {
            lock (db._gate)
                return Task.FromResult<IReadOnlyList<Account>>(db._state.Accounts
                    .Where(a => a.Role == Role.StoreOwner && a.EmailVerified && a.Approval == ApprovalStatus.Approved)
                    .OrderBy(a => a.StoreName).Select(Track).ToList());
        }

        public Task<IReadOnlyList<Account>> ListApprovedDeliveryPersonnelAsync(CancellationToken ct = default)
        {
            lock (db._gate)
                return Task.FromResult<IReadOnlyList<Account>>(db._state.Accounts
                    .Where(a => a.Role == Role.DeliveryPersonnel && a.EmailVerified && a.Approval == ApprovalStatus.Approved)
                    .OrderBy(a => a.Name).Select(Track).ToList());
        }

        public Task<IReadOnlyList<Account>> ListAccountsAsync(Role? role = null, CancellationToken ct = default)
        {
            lock (db._gate)
                return Task.FromResult<IReadOnlyList<Account>>(db._state.Accounts
                    .Where(a => role is null || a.Role == role)
                    .OrderBy(a => a.Name).Select(Track).ToList());
        }

        public Task<IReadOnlyList<OutboxEmail>> ListDueEmailsAsync(DateTimeOffset now, int take, CancellationToken ct)
        {
            lock (db._gate)
            {
                var due = db._state.Emails.Where(e => e.SentAt is null && e.NextAttemptAt <= now)
                    .OrderBy(e => e.CreatedAt).Take(take).Select(Clone).ToList();
                foreach (var e in due) _emails[e.Id] = (e, JsonSerializer.Serialize(e));
                return Task.FromResult<IReadOnlyList<OutboxEmail>>(due);
            }
        }

        public void Add(Account account) => _accounts[account.Id] = (account, null);
        public void Add(OutboxEmail email) => _emails[email.Id] = (email, null);
        public void Add(MarketplaceProduct product) => _products[product.Id] = (product, null);
        public void Add(MarketplaceOrder order) => _orders[order.Id] = (order, null);
        public void Add(OrderChatMessage message) => _chatMessages[message.Id] = message;
        public void Add(DeliveryReview review) => _deliveryReviews[review.Id] = review;
        public void Add(ProductReview review) => _productReviews[review.Id] = review;
        public void Add(StoreReview review) => _storeReviews[review.Id] = review;
        public void Add(MarketplaceComplaint complaint) => _complaints[complaint.Id] = (complaint, null);
        public void Add(StoreAlert alert) => _storeAlerts[alert.Id] = (alert, null);
        public void Add(MarketplaceAlternativeProposal proposal) => _alternativeProposals[proposal.Id] = (proposal, null);

        public Task SaveAsync(CancellationToken ct)
        {
            lock (db._gate)
            {
                var next = Clone(db._state);
                var written = new List<Account>();
                foreach (var (id, (entity, original)) in _accounts)
                {
                    var index = next.Accounts.FindIndex(a => a.Id == id);
                    if (original is null)
                    {
                        if (next.Accounts.Any(a => a.Email == entity.Email)) throw new DuplicateEmailException();
                        next.Accounts.Add(Clone(entity));
                    }
                    else if (entity.Version != original)
                    {
                        if (index < 0 || next.Accounts[index].Version != original) throw new ConcurrencyException();
                        next.Accounts[index] = Clone(entity);
                    }
                    else continue;
                    written.Add(entity);
                }
                var changed = _emails.Values.Where(t => JsonSerializer.Serialize(t.Entity) != t.Original).Select(t => t.Entity).ToList();
                foreach (var email in changed)
                {
                    next.Emails.RemoveAll(e => e.Id == email.Id);
                    next.Emails.Add(Clone(email));
                }
                var writtenProducts = new List<MarketplaceProduct>();
                foreach (var (id, (entity, original)) in _products)
                {
                    var index = next.Products.FindIndex(p => p.Id == id);
                    if (original is null)
                    {
                        if (index >= 0) throw new ConcurrencyException();
                        next.Products.Add(Clone(entity));
                    }
                    else if (entity.Version != original)
                    {
                        if (index < 0 || next.Products[index].Version != original) throw new ConcurrencyException();
                        next.Products[index] = Clone(entity);
                    }
                    else continue;
                    writtenProducts.Add(entity);
                }
                var writtenOrders = new List<MarketplaceOrder>();
                foreach (var (id, (entity, original)) in _orders)
                {
                    var index = next.Orders.FindIndex(o => o.Id == id);
                    if (original is null)
                    {
                        if (index >= 0) throw new ConcurrencyException();
                        next.Orders.Add(Clone(entity));
                    }
                    else if (entity.Version != original)
                    {
                        if (index < 0 || next.Orders[index].Version != original) throw new ConcurrencyException();
                        next.Orders[index] = Clone(entity);
                    }
                    else continue;
                    writtenOrders.Add(entity);
                }
                foreach (var message in _chatMessages.Values)
                {
                    if (next.ChatMessages.Any(m => m.Id == message.Id)) throw new ConcurrencyException();
                    next.ChatMessages.Add(Clone(message));
                }
                foreach (var review in _deliveryReviews.Values)
                {
                    if (next.DeliveryReviews.Any(r => r.Id == review.Id || r.OrderId == review.OrderId)) throw new ConcurrencyException();
                    next.DeliveryReviews.Add(Clone(review));
                }
                foreach (var review in _productReviews.Values)
                {
                    if (next.ProductReviews.Any(r => r.Id == review.Id || r.OrderId == review.OrderId && r.ProductId == review.ProductId))
                        throw new ConcurrencyException();
                    next.ProductReviews.Add(Clone(review));
                }
                foreach (var review in _storeReviews.Values)
                {
                    if (next.StoreReviews.Any(r => r.Id == review.Id || r.OrderId == review.OrderId))
                        throw new ConcurrencyException();
                    next.StoreReviews.Add(Clone(review));
                }
                foreach (var (id, (complaint, original)) in _complaints)
                {
                    var index = next.Complaints.FindIndex(c => c.Id == id);
                    if (original is null)
                    {
                        if (index >= 0) throw new ConcurrencyException();
                        next.Complaints.Add(Clone(complaint));
                    }
                    else if (complaint.Version != original)
                    {
                        if (index < 0 || next.Complaints[index].Version != original) throw new ConcurrencyException();
                        next.Complaints[index] = Clone(complaint);
                    }
                }
                foreach (var (id, (entity, original)) in _storeAlerts)
                {
                    var index = next.StoreAlerts.FindIndex(a => a.Id == id);
                    if (original is null)
                    {
                        if (index >= 0) throw new ConcurrencyException();
                        next.StoreAlerts.Add(Clone(entity));
                    }
                    else if (entity.Version != original)
                    {
                        if (index < 0 || next.StoreAlerts[index].Version != original) throw new ConcurrencyException();
                        next.StoreAlerts[index] = Clone(entity);
                    }
                }
                foreach (var (id, (entity, original)) in _alternativeProposals)
                {
                    var index = next.AlternativeProposals.FindIndex(p => p.Id == id);
                    if (original is null)
                    {
                        if (index >= 0) throw new ConcurrencyException();
                        next.AlternativeProposals.Add(Clone(entity));
                    }
                    else if (entity.Version != original)
                    {
                        if (index < 0 || next.AlternativeProposals[index].Version != original) throw new ConcurrencyException();
                        next.AlternativeProposals[index] = Clone(entity);
                    }
                }
                if (db.FilePath is { } file)
                {
                    File.WriteAllText(file + ".tmp", JsonSerializer.Serialize(next));
                    File.Move(file + ".tmp", file, overwrite: true);
                }
                db._state = next;
                foreach (var a in written) _accounts[a.Id] = (a, a.Version);
                foreach (var e in changed) _emails[e.Id] = (e, JsonSerializer.Serialize(e));
                foreach (var p in writtenProducts) _products[p.Id] = (p, p.Version);
                foreach (var o in writtenOrders) _orders[o.Id] = (o, o.Version);
                _chatMessages.Clear();
                _deliveryReviews.Clear();
                _productReviews.Clear();
                _storeReviews.Clear();
                _complaints.Clear();
                _storeAlerts.Clear();
                _alternativeProposals.Clear();
            }
            return Task.CompletedTask;
        }
    }

    private string? FilePath => path;
}
