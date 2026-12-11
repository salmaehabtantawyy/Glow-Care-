using GlowCare.Core;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.DependencyInjection;

namespace GlowCare.Infrastructure.SqlServer;

public sealed class GlowCareDbContext(DbContextOptions<GlowCareDbContext> options) : DbContext(options), IGlowCareData, IMarketplaceData
{
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<OutboxEmail> Emails => Set<OutboxEmail>();
    public DbSet<MarketplaceProduct> Products => Set<MarketplaceProduct>();
    public DbSet<MarketplaceOrder> Orders => Set<MarketplaceOrder>();
    public DbSet<MarketplaceOrderItem> OrderItems => Set<MarketplaceOrderItem>();
    public DbSet<OrderChatMessage> ChatMessages => Set<OrderChatMessage>();
    public DbSet<DeliveryReview> DeliveryReviews => Set<DeliveryReview>();
    public DbSet<StoreAreaDeliveryFee> StoreAreaDeliveryFees => Set<StoreAreaDeliveryFee>();
    public DbSet<OrderStatusHistory> OrderStatusHistory => Set<OrderStatusHistory>();
    public DbSet<ProductReview> ProductReviews => Set<ProductReview>();
    public DbSet<StoreReview> StoreReviews => Set<StoreReview>();
    public DbSet<MarketplaceComplaint> Complaints => Set<MarketplaceComplaint>();
    public DbSet<StoreAlert> StoreAlerts => Set<StoreAlert>();
    public DbSet<MarketplaceAlternativeProposal> AlternativeProposals => Set<MarketplaceAlternativeProposal>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Account>(e =>
        {
            e.HasKey(a => a.Id);
            e.Property(a => a.Id).ValueGeneratedNever();
            e.Property(a => a.Name).HasMaxLength(200);
            e.Property(a => a.Email).HasMaxLength(254);
            e.HasIndex(a => a.Email).IsUnique();
            e.Property(a => a.Role).HasConversion<string>().HasMaxLength(30);
            e.Property(a => a.Approval).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(a => a.Approval);
            e.Property(a => a.Language).HasMaxLength(2);
            e.Property(a => a.RejectionReason).HasMaxLength(2000);
            e.Property(a => a.VerificationTokenHash).HasMaxLength(64);
            e.HasIndex(a => a.VerificationTokenHash);
            e.Property(a => a.StoreName).HasMaxLength(200);
            e.Property(a => a.SuspensionReason).HasMaxLength(2000);
            e.Property(a => a.WorkingArea).HasMaxLength(100);
            e.Property(a => a.DeliveryAddress).HasMaxLength(1000);
            e.Property(a => a.VehicleDetails).HasMaxLength(1000);
            e.Property(a => a.DefaultDeliveryFee).HasPrecision(12, 2);
            e.Property(a => a.Version).IsConcurrencyToken();
            e.Ignore(a => a.RequiresApproval);
            e.Ignore(a => a.CanOperate);
            e.HasMany(a => a.Documents).WithOne().HasForeignKey(d => d.AccountId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(a => a.DeliveryFees).WithOne().HasForeignKey(f => f.StoreOwnerId).OnDelete(DeleteBehavior.Cascade);
        });
        model.Entity<StoreAreaDeliveryFee>(e =>
        {
            e.HasKey(f => f.Id);
            e.Property(f => f.Id).ValueGeneratedNever();
            e.Property(f => f.AreaCode).HasMaxLength(100);
            e.Property(f => f.Fee).HasPrecision(12, 2);
            e.Property(f => f.Version).IsConcurrencyToken();
            e.HasIndex(f => new { f.StoreOwnerId, f.AreaCode }).IsUnique();
        });
        model.Entity<AccountDocument>(e =>
        {
            e.HasKey(d => d.Id);
            e.Property(d => d.Id).ValueGeneratedNever();
            e.Property(d => d.Type).HasConversion<string>().HasMaxLength(40);
            e.Property(d => d.FileName).HasMaxLength(150);
            e.Property(d => d.ContentType).HasMaxLength(50);
            e.Property(d => d.StorageKey).HasMaxLength(32);
        });
        model.Entity<OutboxEmail>(e =>
        {
            e.HasKey(m => m.Id);
            e.Property(m => m.Id).ValueGeneratedNever();
            e.Property(m => m.To).HasMaxLength(254);
            e.Property(m => m.Subject).HasMaxLength(300);
            e.Property(m => m.LastError).HasMaxLength(200);
            e.HasIndex(m => new { m.SentAt, m.NextAttemptAt });
        });
        model.Entity<MarketplaceProduct>(e =>
        {
            e.HasKey(p => p.Id);
            e.Property(p => p.Id).ValueGeneratedNever();
            e.Property(p => p.Brand).HasMaxLength(100);
            e.Property(p => p.Name).HasMaxLength(200);
            e.Property(p => p.NameAr).HasMaxLength(200);
            e.Property(p => p.Category).HasMaxLength(100);
            e.Property(p => p.Description).HasMaxLength(2000);
            e.Property(p => p.Price).HasPrecision(12, 2);
            e.Property(p => p.Version).IsConcurrencyToken();
            e.HasOne<Account>().WithMany().HasForeignKey(p => p.StoreOwnerId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(p => p.Images).WithOne().HasForeignKey(i => i.ProductId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(p => new { p.StoreOwnerId, p.IsAvailable });
        });
        model.Entity<MarketplaceProductImage>(e =>
        {
            e.HasKey(i => i.Id);
            e.Property(i => i.Id).ValueGeneratedNever();
            e.Property(i => i.StorageKey).HasMaxLength(32);
            e.Property(i => i.ContentType).HasMaxLength(30);
        });
        model.Entity<MarketplaceOrder>(e =>
        {
            e.HasKey(o => o.Id);
            e.Property(o => o.Id).ValueGeneratedNever();
            e.Property(o => o.Status).HasConversion<string>().HasMaxLength(30);
            e.Property(o => o.DestinationAddress).HasMaxLength(1000);
            e.Property(o => o.DestinationArea).HasMaxLength(100);
            e.Property(o => o.PhoneNumber).HasMaxLength(40);
            e.Property(o => o.AdditionalPhoneNumber).HasMaxLength(40);
            e.Property(o => o.PaymentMethod).HasMaxLength(30);
            e.Property(o => o.CancellationReason).HasMaxLength(1000);
            e.Property(o => o.RefundAmount).HasPrecision(12, 2);
            e.Property(o => o.DeliveryFeeResponsibility).HasMaxLength(30);
            e.Property(o => o.DeliveryExceptionReason).HasMaxLength(1000);
            e.Property(o => o.DeliveryResolutionStatus).HasConversion<string>().HasMaxLength(30);
            e.Property(o => o.DeliveryResolutionNote).HasMaxLength(1000);
            e.Property(o => o.DeliveryFee).HasPrecision(12, 2);
            e.Property(o => o.Version).IsConcurrencyToken();
            e.Property(o => o.DestinationLatitude).HasPrecision(9, 6);
            e.Property(o => o.DestinationLongitude).HasPrecision(9, 6);
            e.Property(o => o.CurrentLatitude).HasPrecision(9, 6);
            e.Property(o => o.CurrentLongitude).HasPrecision(9, 6);
            e.HasOne<Account>().WithMany().HasForeignKey(o => o.CustomerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Account>().WithMany().HasForeignKey(o => o.StoreOwnerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Account>().WithMany().HasForeignKey(o => o.DeliveryPersonnelId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(o => o.Items).WithOne().HasForeignKey(i => i.OrderId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(o => o.StatusHistory).WithOne().HasForeignKey(h => h.OrderId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(o => new { o.Status, o.DeliveryPersonnelId, o.CreatedAt });
            e.HasIndex(o => new { o.CustomerId, o.CreatedAt });
        });
        model.Entity<OrderStatusHistory>(e =>
        {
            e.HasKey(h => h.Id);
            e.Property(h => h.Id).ValueGeneratedNever();
            e.Property(h => h.Status).HasConversion<string>().HasMaxLength(30);
            e.Property(h => h.Note).HasMaxLength(1000);
            e.Property(h => h.Version).IsConcurrencyToken();
            e.HasIndex(h => new { h.OrderId, h.ChangedAt });
        });
        model.Entity<MarketplaceOrderItem>(e =>
        {
            e.HasKey(i => i.Id);
            e.Property(i => i.Id).ValueGeneratedNever();
            e.Property(i => i.ProductName).HasMaxLength(200);
            e.Property(i => i.UnitPrice).HasPrecision(12, 2);
            e.HasOne<MarketplaceProduct>().WithMany().HasForeignKey(i => i.ProductId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<OrderChatMessage>(e =>
        {
            e.HasKey(m => m.Id);
            e.Property(m => m.Id).ValueGeneratedNever();
            e.Property(m => m.Message).HasMaxLength(2000);
            e.HasOne<MarketplaceOrder>().WithMany().HasForeignKey(m => m.OrderId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Account>().WithMany().HasForeignKey(m => m.SenderId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(m => new { m.OrderId, m.CreatedAt });
        });
        model.Entity<DeliveryReview>(e =>
        {
            e.HasKey(r => r.Id);
            e.Property(r => r.Id).ValueGeneratedNever();
            e.Property(r => r.Comment).HasMaxLength(1000);
            e.HasOne<MarketplaceOrder>().WithMany().HasForeignKey(r => r.OrderId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Account>().WithMany().HasForeignKey(r => r.CustomerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Account>().WithMany().HasForeignKey(r => r.DeliveryPersonnelId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(r => r.DeliveryPersonnelId);
            e.HasIndex(r => r.OrderId).IsUnique();
        });
        model.Entity<ProductReview>(e =>
        {
            e.HasKey(r => r.Id);
            e.Property(r => r.Id).ValueGeneratedNever();
            e.Property(r => r.Comment).HasMaxLength(1000);
            e.Property(r => r.Version).IsConcurrencyToken();
            e.HasOne<MarketplaceOrder>().WithMany().HasForeignKey(r => r.OrderId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Account>().WithMany().HasForeignKey(r => r.CustomerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Account>().WithMany().HasForeignKey(r => r.StoreOwnerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<MarketplaceProduct>().WithMany().HasForeignKey(r => r.ProductId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(r => r.ProductId);
            e.HasIndex(r => new { r.OrderId, r.ProductId }).IsUnique();
        });
        model.Entity<StoreReview>(e =>
        {
            e.HasKey(r => r.Id);
            e.Property(r => r.Id).ValueGeneratedNever();
            e.Property(r => r.Comment).HasMaxLength(1000);
            e.Property(r => r.Version).IsConcurrencyToken();
            e.HasOne<MarketplaceOrder>().WithMany().HasForeignKey(r => r.OrderId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Account>().WithMany().HasForeignKey(r => r.CustomerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Account>().WithMany().HasForeignKey(r => r.StoreOwnerId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(r => r.StoreOwnerId);
            e.HasIndex(r => r.OrderId).IsUnique();
        });
        model.Entity<StoreAlert>(e =>
        {
            e.HasKey(a => a.Id);
            e.Property(a => a.Id).ValueGeneratedNever();
            e.Property(a => a.Type).HasConversion<string>().HasMaxLength(30);
            e.Property(a => a.Message).HasMaxLength(1000);
            e.Property(a => a.Version).IsConcurrencyToken();
            e.HasIndex(a => new { a.StoreOwnerId, a.IsRead, a.CreatedAt });
        });
        model.Entity<MarketplaceAlternativeProposal>(e =>
        {
            e.HasKey(p => p.Id);
            e.Property(p => p.Id).ValueGeneratedNever();
            e.Property(p => p.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(p => p.Version).IsConcurrencyToken();
            e.HasIndex(p => new { p.OrderId, p.Status });
        });
        model.Entity<MarketplaceComplaint>(e =>
        {
            e.HasKey(c => c.Id);
            e.Property(c => c.Id).ValueGeneratedNever();
            e.Property(c => c.Type).HasConversion<string>().HasMaxLength(20);
            e.Property(c => c.Subject).HasMaxLength(160);
            e.Property(c => c.Message).HasMaxLength(5000);
            e.Property(c => c.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(c => c.Classification).HasMaxLength(100);
            e.Property(c => c.AdminReply).HasMaxLength(5000);
            e.Property(c => c.Decision).HasMaxLength(100);
            e.Property(c => c.RefundAmount).HasPrecision(12, 2);
            e.Property(c => c.FeeResponsibility).HasMaxLength(30);
            e.Property(c => c.DeliveryFeeResponsibility).HasMaxLength(30);
            e.Property(c => c.Version).IsConcurrencyToken();
            e.HasOne<MarketplaceOrder>().WithMany().HasForeignKey(c => c.OrderId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Account>().WithMany().HasForeignKey(c => c.CustomerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<MarketplaceProduct>().WithMany().HasForeignKey(c => c.ProductId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Account>().WithMany().HasForeignKey(c => c.StoreOwnerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Account>().WithMany().HasForeignKey(c => c.DeliveryPersonnelId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(c => new { c.CustomerId, c.CreatedAt });
            e.HasIndex(c => c.OrderId);
        });
    }

    private IQueryable<Account> WithDocuments => Accounts.Include(a => a.Documents).Include(a => a.DeliveryFees);

    public Task<Account?> FindByIdAsync(Guid id, CancellationToken ct = default) =>
        WithDocuments.FirstOrDefaultAsync(a => a.Id == id, ct);

    public Task<Account?> FindByEmailAsync(string normalizedEmail, CancellationToken ct = default) =>
        WithDocuments.FirstOrDefaultAsync(a => a.Email == normalizedEmail, ct);

    public Task<Account?> FindByVerificationHashAsync(string tokenHash, CancellationToken ct = default) =>
        WithDocuments.FirstOrDefaultAsync(a => a.VerificationTokenHash == tokenHash, ct);

    public async Task<IReadOnlyList<Account>> ListPendingApprovalsAsync(CancellationToken ct = default) =>
        await WithDocuments.Where(a => a.EmailVerified && a.Approval == ApprovalStatus.Pending)
            .OrderBy(a => a.CreatedAt).ToListAsync(ct);

    public async Task<IReadOnlyList<Account>> ListApprovedStoreOwnersAsync(CancellationToken ct = default) =>
        await Accounts.Where(a => a.Role == Role.StoreOwner && a.EmailVerified && a.Approval == ApprovalStatus.Approved)
            .OrderBy(a => a.StoreName).ToListAsync(ct);

    public async Task<IReadOnlyList<Account>> ListApprovedDeliveryPersonnelAsync(CancellationToken ct = default) =>
        await Accounts.Where(a => a.Role == Role.DeliveryPersonnel && a.EmailVerified && a.Approval == ApprovalStatus.Approved)
            .OrderBy(a => a.Name).ToListAsync(ct);

    public async Task<IReadOnlyList<Account>> ListAccountsAsync(Role? role = null, CancellationToken ct = default)
    {
        var query = WithDocuments.AsQueryable();
        if (role is not null) query = query.Where(a => a.Role == role);
        return await query.OrderBy(a => a.Name).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<OutboxEmail>> ListDueEmailsAsync(DateTimeOffset now, int take, CancellationToken ct = default) =>
        await Emails.Where(m => m.SentAt == null && m.NextAttemptAt <= now)
            .OrderBy(m => m.CreatedAt).Take(take).ToListAsync(ct);

    public Task<MarketplaceProduct?> FindProductAsync(Guid id, CancellationToken ct = default) =>
        Products.Include(p => p.Images).FirstOrDefaultAsync(p => p.Id == id, ct);

    public async Task<IReadOnlyList<MarketplaceProduct>> ListProductsAsync(Guid? storeOwnerId = null, CancellationToken ct = default) =>
        await Products.Include(p => p.Images)
            .Where(p => storeOwnerId == null || p.StoreOwnerId == storeOwnerId).ToListAsync(ct);

    public Task<MarketplaceOrder?> FindOrderAsync(Guid id, CancellationToken ct = default) =>
        Orders.Include(o => o.Items).Include(o => o.StatusHistory).FirstOrDefaultAsync(o => o.Id == id, ct);

    public async Task<IReadOnlyList<MarketplaceOrder>> ListOrdersAsync(Guid? customerId = null, Guid? storeOwnerId = null, Guid? deliveryPersonnelId = null, bool unassignedOnly = false, CancellationToken ct = default)
    {
        var query = Orders.Include(o => o.Items).Include(o => o.StatusHistory).AsQueryable();
        if (customerId is not null) query = query.Where(o => o.CustomerId == customerId);
        if (storeOwnerId is not null) query = query.Where(o => o.StoreOwnerId == storeOwnerId);
        if (deliveryPersonnelId is not null) query = query.Where(o => o.DeliveryPersonnelId == deliveryPersonnelId);
        if (unassignedOnly) query = query.Where(o => o.Status == OrderStatus.ReadyForPickup);
        return await query.OrderByDescending(o => o.CreatedAt).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<OrderChatMessage>> ListChatMessagesAsync(Guid orderId, CancellationToken ct = default) =>
        await ChatMessages.Where(m => m.OrderId == orderId).OrderBy(m => m.CreatedAt).ToListAsync(ct);

    public async Task<IReadOnlyList<DeliveryReview>> ListDeliveryReviewsAsync(Guid deliveryPersonnelId, CancellationToken ct = default) =>
        await DeliveryReviews.Where(r => r.DeliveryPersonnelId == deliveryPersonnelId).OrderByDescending(r => r.CreatedAt).ToListAsync(ct);

    public async Task<IReadOnlyList<ProductReview>> ListProductReviewsAsync(Guid productId, CancellationToken ct = default) =>
        await ProductReviews.Where(r => r.ProductId == productId).OrderByDescending(r => r.CreatedAt).ToListAsync(ct);

    public async Task<IReadOnlyList<StoreReview>> ListStoreReviewsAsync(Guid storeOwnerId, CancellationToken ct = default) =>
        await StoreReviews.Where(r => r.StoreOwnerId == storeOwnerId).OrderByDescending(r => r.CreatedAt).ToListAsync(ct);

    public async Task<IReadOnlyList<StoreAlert>> ListStoreAlertsAsync(Guid storeOwnerId, CancellationToken ct = default) =>
        await StoreAlerts.Where(a => a.StoreOwnerId == storeOwnerId).OrderByDescending(a => a.CreatedAt).ToListAsync(ct);

    public async Task<IReadOnlyList<MarketplaceAlternativeProposal>> ListAlternativeProposalsAsync(
        Guid? orderId = null, Guid? customerId = null, Guid? storeOwnerId = null, CancellationToken ct = default)
    {
        var query = AlternativeProposals.AsQueryable();
        if (orderId is not null) query = query.Where(p => p.OrderId == orderId);
        if (customerId is not null) query = query.Where(p => p.CustomerId == customerId);
        if (storeOwnerId is not null) query = query.Where(p => p.StoreOwnerId == storeOwnerId);
        return await query.OrderByDescending(p => p.CreatedAt).ToListAsync(ct);
    }

    public Task<MarketplaceAlternativeProposal?> FindAlternativeProposalAsync(Guid id, CancellationToken ct = default) =>
        AlternativeProposals.FirstOrDefaultAsync(p => p.Id == id, ct);

    public async Task<IReadOnlyList<MarketplaceComplaint>> ListComplaintsAsync(CancellationToken ct = default) =>
        await Complaints
            .OrderBy(c => c.TargetAt == default ? c.CreatedAt.AddHours(48) : c.TargetAt)
            .ThenByDescending(c => c.CreatedAt).ToListAsync(ct);

    public Task<MarketplaceComplaint?> FindComplaintAsync(Guid id, CancellationToken ct = default) =>
        Complaints.FirstOrDefaultAsync(c => c.Id == id, ct);

    void IGlowCareData.Add(Account account) => Accounts.Add(account);
    void IGlowCareData.Add(OutboxEmail email) => Emails.Add(email);
    void IMarketplaceData.Add(MarketplaceProduct product) => Products.Add(product);
    void IMarketplaceData.Add(MarketplaceOrder order) => Orders.Add(order);
    void IMarketplaceData.Add(OrderChatMessage message) => ChatMessages.Add(message);
    void IMarketplaceData.Add(DeliveryReview review) => DeliveryReviews.Add(review);
    void IMarketplaceData.Add(ProductReview review) => ProductReviews.Add(review);
    void IMarketplaceData.Add(StoreReview review) => StoreReviews.Add(review);
    void IMarketplaceData.Add(MarketplaceComplaint complaint) => Complaints.Add(complaint);
    void IMarketplaceData.Add(StoreAlert alert) => StoreAlerts.Add(alert);
    void IMarketplaceData.Add(MarketplaceAlternativeProposal proposal) => AlternativeProposals.Add(proposal);

    async Task IGlowCareData.SaveAsync(CancellationToken ct)
    {
        try { await SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { throw new ConcurrencyException(); }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 } sql && sql.Message.Contains("IX_Accounts_Email"))
        {
            throw new DuplicateEmailException();
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            throw new ConcurrencyException();
        }
    }

    Task IMarketplaceData.SaveAsync(CancellationToken ct) => ((IGlowCareData)this).SaveAsync(ct);
}

public static class SqlServerSetup
{
    public static void AddGlowCareSqlServer(IServiceCollection services, string connectionString)
    {
        services.AddDbContext<GlowCareDbContext>(o => o.UseSqlServer(connectionString, sql => sql.EnableRetryOnFailure()));
        services.AddScoped<IGlowCareData>(sp => sp.GetRequiredService<GlowCareDbContext>());
        services.AddScoped<IMarketplaceData>(sp => sp.GetRequiredService<GlowCareDbContext>());
    }

    public static Task MigrateAsync(IServiceProvider services) =>
        services.GetRequiredService<GlowCareDbContext>().Database.MigrateAsync();
}

/// <summary>Used only by the "dotnet ef" tool.</summary>
public sealed class DesignTimeFactory : IDesignTimeDbContextFactory<GlowCareDbContext>
{
    public GlowCareDbContext CreateDbContext(string[] args) => new(new DbContextOptionsBuilder<GlowCareDbContext>()
        .UseSqlServer(Environment.GetEnvironmentVariable("ConnectionStrings__GlowCare")
            ?? "Server=(localdb)\\mssqllocaldb;Database=GlowCare;Trusted_Connection=True")
        .Options);
}
