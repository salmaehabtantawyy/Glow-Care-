using GlowCare.Core;

namespace GlowCare.Api;

public static class DemoMarketplaceInitializer
{
    private static readonly IReadOnlyDictionary<string, string> StoreEmails = new Dictionary<string, string>
    {
        ["rose-and-root"] = "demo.store@glowcare.test",
        ["olive-bloom"] = "demo.olive@glowcare.test",
        ["petal-beauty"] = "demo.petal@glowcare.test",
    };

    public static async Task SeedAsync(IGlowCareData accounts, IMarketplaceData marketplace, CancellationToken ct = default)
    {
        if ((await marketplace.ListProductsAsync(ct: ct)).Count > 0) return;

        foreach (var store in DemoCatalog.Stores)
        {
            var owner = await accounts.FindByEmailAsync(StoreEmails[store.Slug], ct);
            if (owner is null) throw new InvalidOperationException($"Demo store account for '{store.Slug}' was not initialized.");
            foreach (var item in store.Products)
            {
                marketplace.Add(new MarketplaceProduct
                {
                    StoreOwnerId = owner.Id,
                    Name = item.Name,
                    NameAr = item.NameAr,
                    Category = item.Category,
                    CategoryAr = item.CategoryAr,
                    Description = item.Description,
                    DescriptionAr = item.DescriptionAr,
                    Price = item.Price,
                    Quantity = 24,
                    LowStockThreshold = 5,
                });
            }
        }

        await marketplace.SaveAsync(ct);
    }

    public static string EmailFor(string slug) => StoreEmails[slug];
}
