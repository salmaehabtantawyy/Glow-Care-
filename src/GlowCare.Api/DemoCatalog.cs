namespace GlowCare.Api;

public sealed record DemoProduct(
    string Name, string NameAr, string Category, string CategoryAr, string Description, string DescriptionAr, decimal Price,
    string Brand = "",
    Guid Id = default, Guid StoreOwnerId = default, int Quantity = 0, int LowStockThreshold = 5, bool IsAvailable = true,
    IReadOnlyList<ProductImageResponse>? Images = null,
    decimal Rating = 0m, int ReviewCount = 0, IReadOnlyList<ProductReviewResponse>? Reviews = null);

public sealed record ProductImageResponse(Guid Id, string Url);

public sealed record DemoStore(string Slug, string Name, string Owner, string Description, string DescriptionAr, decimal Rating, int ReviewCount, IReadOnlyList<DemoProduct> Products, Guid StoreOwnerId = default, IReadOnlyList<StoreReviewResponse>? Reviews = null);
public sealed record ProductReviewResponse(int Rating, string Comment, DateTimeOffset CreatedAt);
public sealed record StoreReviewResponse(int Rating, string Comment, DateTimeOffset CreatedAt);

public sealed record DemoDeliveryPerson(string Slug, string Name, string Description, string DescriptionAr, decimal Rating, int CompletedDeliveries, IReadOnlyList<string>? Reviews = null);

public sealed record DemoCatalogData(IReadOnlyList<DemoStore> Stores, IReadOnlyList<DemoDeliveryPerson> DeliveryPersonnel);

public sealed record DemoComplaint(string Id, string Customer, string Email, string Type, string Subject, string Details, DateTimeOffset CreatedAt);

public static class DemoComplaints
{
    public static IReadOnlyList<DemoComplaint> Create(DateTimeOffset now) =>
    [
        new("DEMO-1001", "Nadia Demo", "nadia.demo@glowcare.test", "order", "Order arrived later than expected",
            "My skincare order arrived a day late. Please let me know how delivery estimates are handled.", now.AddHours(-2)),
        new("DEMO-1002", "Karim Sample", "karim.sample@glowcare.test", "store", "Product packaging was damaged",
            "The moisturizer container was cracked when I opened the parcel. The product appears unused.", now.AddHours(-7)),
        new("DEMO-1003", "Salma Example", "salma.example@glowcare.test", "delivery", "Delivery update was unclear",
            "I could not tell when the courier would arrive and would appreciate clearer delivery updates.", now.AddDays(-1)),
    ];
}

public static class DemoCatalog
{
    public static IReadOnlyList<DemoStore> Stores { get; } =
    [
        new("rose-and-root", "Rose & Root", "Maya Hassan", "Thoughtful skincare made for everyday routines.", "عناية بالبشرة بتفاصيل مدروسة لروتينك اليومي.", 4.9m, 128,
        [
            new("Rosewater Cleanser", "غسول ماء الورد", "Skincare", "العناية بالبشرة", "A gentle daily cleanser with rose water.", "غسول يومي لطيف بماء الورد.", 18.00m),
            new("Vitamin C Serum", "سيروم فيتامين سي", "Skincare", "العناية بالبشرة", "A lightweight serum for a fresh, radiant look.", "سيروم خفيف لإشراقة ونضارة البشرة.", 32.50m),
            new("Cloud Cream", "كريم كلاود", "Skincare", "العناية بالبشرة", "A soft, hydrating cream for daily use.", "كريم ناعم ومرطب للاستخدام اليومي.", 24.00m),
            new("Petal Eau de Parfum", "عطر بتلات", "Perfume", "عطور", "A delicate floral scent for everyday wear.", "عطر زهري رقيق للاستخدام اليومي.", 39.00m),
        ]),
        new("olive-bloom", "Olive Bloom", "Lina Farouk", "Plant-inspired care for skin and hair.", "عناية بالبشرة والشعر مستوحاة من النباتات.", 4.8m, 96,
        [
            new("Olive Hair Mask", "ماسك الزيتون للشعر", "Haircare", "العناية بالشعر", "A nourishing mask for soft, manageable hair.", "ماسك مغذٍ لشعر ناعم وسهل التصفيف.", 27.00m),
            new("Daily Face Oil", "زيت الوجه اليومي", "Skincare", "العناية بالبشرة", "A light botanical oil for your evening routine.", "زيت نباتي خفيف لروتينك المسائي.", 21.00m),
            new("Aloe Body Lotion", "لوشن الجسم بالألوفيرا", "Bodycare", "العناية بالجسم", "Aloe lotion that leaves skin feeling comfortable.", "لوشن ألوفيرا يمنح البشرة إحساساً بالراحة.", 16.50m),
            new("Olive Blossom Perfume", "عطر زهر الزيتون", "Perfume", "عطور", "A fresh green fragrance inspired by olive blossoms.", "عطر أخضر منعش مستوحى من أزهار الزيتون.", 35.00m),
        ]),
        new("petal-beauty", "Petal Beauty", "Nour Samir", "Simple beauty essentials with a little floral touch.", "أساسيات جمال بسيطة بلمسة زهرية.", 4.7m, 74,
        [
            new("Tinted Lip Balm", "بلسم شفاه ملون", "Makeup", "مكياج", "A smooth balm with a soft tint.", "بلسم ناعم بلون خفيف.", 12.00m),
            new("Gentle Hand Cream", "كريم اليدين اللطيف", "Bodycare", "العناية بالجسم", "A quick-absorbing cream for busy hands.", "كريم سريع الامتصاص لليدين.", 10.50m),
            new("Lavender Mist", "رذاذ اللافندر", "Bodycare", "العناية بالجسم", "A refreshing lavender mist for a calm moment.", "رذاذ لافندر منعش للحظات من الهدوء.", 14.00m),
            new("Vanilla Bloom Perfume", "عطر زهر الفانيليا", "Perfume", "عطور", "A warm vanilla scent with a soft floral finish.", "عطر فانيليا دافئ بلمسة زهرية ناعمة.", 31.00m),
        ]),
    ];

}
