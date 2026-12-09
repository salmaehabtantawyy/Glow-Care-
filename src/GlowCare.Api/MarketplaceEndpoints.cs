using System.Security.Claims;
using GlowCare.Core;
using Microsoft.Extensions.Options;

namespace GlowCare.Api;

/// <summary>Payload for creating or updating a store product.</summary>
public sealed record ProductRequest(string? Name, string? NameAr, string? Category, string? CategoryAr, string? Description, string? DescriptionAr, decimal Price, int Quantity, int LowStockThreshold);
/// <summary>A product added to a customer checkout.</summary>
public sealed record CheckoutLineRequest(Guid ProductId, int Quantity);
/// <summary>Customer contact and delivery details for cash-on-delivery checkout.</summary>
public sealed record CheckoutRequest(string? DestinationAddress, string? DestinationArea, string? PhoneNumber, string? AdditionalPhoneNumber, decimal? DestinationLatitude, decimal? DestinationLongitude, IReadOnlyList<CheckoutLineRequest>? Items);
/// <summary>Courier's latest location for an active delivery.</summary>
public sealed record LocationRequest(decimal Latitude, decimal Longitude);
/// <summary>Message sent by a customer or the assigned courier.</summary>
public sealed record ChatRequest(string? Message);
/// <summary>Customer rating and written review after a delivery.</summary>
public sealed record ReviewRequest(int Rating, string? Comment);

/// <summary>Product inventory visible to a store owner or customer.</summary>
public sealed record ProductResponse(Guid Id, Guid StoreOwnerId, string Name, string NameAr, string Category, string CategoryAr, string Description, string DescriptionAr, decimal Price, int Quantity, int LowStockThreshold, bool IsAvailable);
/// <summary>Order line stored with its purchase-time name and price.</summary>
public sealed record OrderItemResponse(Guid ProductId, string ProductName, decimal UnitPrice, int Quantity);
/// <summary>Full order details for its customer or assigned courier.</summary>
public sealed record OrderResponse(Guid Id, string Status, string StoreName, string? CourierName, string DestinationAddress, string DestinationArea, string PhoneNumber, string? AdditionalPhoneNumber, string PaymentMethod, decimal? DestinationLatitude, decimal? DestinationLongitude, decimal? CurrentLatitude, decimal? CurrentLongitude, DateTimeOffset CreatedAt, DateTimeOffset? DeliveredAt, IReadOnlyList<OrderItemResponse> Items, decimal Total);

public static class MarketplaceEndpoints
{
    public static void MapMarketplace(this IEndpointRouteBuilder routes)
    {
        var api = routes.MapGroup("/api");

        var store = api.MapGroup("/store").RequireAuthorization("StoreOwner");
        store.MapGet("/products", async (ClaimsPrincipal user, IMarketplaceData data, CancellationToken ct) =>
            Results.Ok((await data.ListProductsAsync(user.UserId(), ct)).Select(Product)));
        store.MapGet("/low-stock", async (ClaimsPrincipal user, IMarketplaceData data, CancellationToken ct) =>
            Results.Ok((await data.ListProductsAsync(user.UserId(), ct))
                .Where(p => p.Quantity <= p.LowStockThreshold).Select(Product)));
        store.MapGet("/orders", async (ClaimsPrincipal user, IMarketplaceData data, CancellationToken ct) =>
        {
            var orders = await data.ListOrdersAsync(storeOwnerId: user.UserId(), ct: ct);
            return Results.Ok(orders.Select(o => new
            {
                o.Id, status = o.Status.ToString(), o.DestinationArea, o.CreatedAt, o.DeliveredAt,
                items = o.Items.Select(i => new { i.ProductName, i.Quantity, i.UnitPrice }),
                total = o.Items.Sum(i => i.UnitPrice * i.Quantity),
            }));
        });
        store.MapPost("/products", async (ProductRequest body, ClaimsPrincipal user, IMarketplaceData data, CancellationToken ct) =>
        {
            var errors = ValidateProduct(body);
            if (errors.Count > 0) return Endpoints.Fail(errors);
            var product = new MarketplaceProduct
            {
                StoreOwnerId = user.UserId(),
                Name = body.Name!.Trim(),
                NameAr = Clean(body.NameAr, body.Name),
                Category = body.Category!.Trim(),
                CategoryAr = Clean(body.CategoryAr, body.Category),
                Description = body.Description!.Trim(),
                DescriptionAr = Clean(body.DescriptionAr, body.Description),
                Price = body.Price,
                Quantity = body.Quantity,
                LowStockThreshold = body.LowStockThreshold,
                IsAvailable = body.Quantity > 0,
            };
            data.Add(product);
            await data.SaveAsync(ct);
            return Results.Created($"/api/store/products/{product.Id}", Product(product));
        });
        store.MapPut("/products/{id:guid}", async (Guid id, ProductRequest body, ClaimsPrincipal user, IMarketplaceData data, CancellationToken ct) =>
        {
            var errors = ValidateProduct(body);
            if (errors.Count > 0) return Endpoints.Fail(errors);
            var product = await data.FindProductAsync(id, ct);
            if (product is null || product.StoreOwnerId != user.UserId()) return Endpoints.Fail([new("", "not_found")]);
            product.Name = body.Name!.Trim();
            product.NameAr = Clean(body.NameAr, body.Name);
            product.Category = body.Category!.Trim();
            product.CategoryAr = Clean(body.CategoryAr, body.Category);
            product.Description = body.Description!.Trim();
            product.DescriptionAr = Clean(body.DescriptionAr, body.Description);
            product.Price = body.Price;
            product.Quantity = body.Quantity;
            product.LowStockThreshold = body.LowStockThreshold;
            product.IsAvailable = body.Quantity > 0;
            product.Version = Guid.NewGuid();
            await data.SaveAsync(ct);
            return Results.Ok(Product(product));
        });

        var customer = api.MapGroup("").RequireAuthorization("Customer");
        customer.MapPost("/orders/checkout", async (
            CheckoutRequest body, ClaimsPrincipal user, IGlowCareData accounts, IMarketplaceData data,
            IOptions<GlowCareOptions> options, TimeProvider clock, CancellationToken ct) =>
        {
            var errors = ValidateCheckout(body, options.Value);
            if (errors.Count > 0) return Endpoints.Fail(errors);
            var lines = body.Items!;
            if (lines.Select(i => i.ProductId).Distinct().Count() != lines.Count)
                return Endpoints.Fail([new("items", "duplicate_item")]);

            var products = new List<(MarketplaceProduct Product, int Quantity)>();
            foreach (var line in lines)
            {
                var product = await data.FindProductAsync(line.ProductId, ct);
                if (product is null || !product.IsAvailable)
                    return Endpoints.Fail([new("items", "stock_unavailable")]);
                if (product.Quantity < line.Quantity)
                    return Endpoints.Fail([new("items", "stock_unavailable")]);
                var owner = await accounts.FindByIdAsync(product.StoreOwnerId, ct);
                if (owner is null || !owner.CanOperate)
                    return Endpoints.Fail([new("items", "store_unavailable")]);
                products.Add((product, line.Quantity));
            }

            var now = clock.GetUtcNow();
            var orders = products.GroupBy(x => x.Product.StoreOwnerId).Select(group =>
            {
                var order = new MarketplaceOrder
                {
                    CustomerId = user.UserId(),
                    StoreOwnerId = group.Key,
                    DestinationAddress = body.DestinationAddress!.Trim(),
                    DestinationArea = body.DestinationArea!,
                    PhoneNumber = body.PhoneNumber!.Trim(),
                    AdditionalPhoneNumber = NullIfBlank(body.AdditionalPhoneNumber),
                    DestinationLatitude = body.DestinationLatitude,
                    DestinationLongitude = body.DestinationLongitude,
                    CreatedAt = now,
                };
                order.Items = group.Select(x => new MarketplaceOrderItem
                {
                    OrderId = order.Id,
                    ProductId = x.Product.Id,
                    ProductName = x.Product.Name,
                    UnitPrice = x.Product.Price,
                    Quantity = x.Quantity,
                }).ToList();
                return order;
            }).ToList();

            foreach (var (product, quantity) in products)
            {
                product.Quantity -= quantity;
                product.IsAvailable = product.Quantity > 0;
                product.Version = Guid.NewGuid();
            }
            foreach (var order in orders) data.Add(order);
            await data.SaveAsync(ct);
            var responses = new List<OrderResponse>();
            foreach (var order in orders)
            {
                var owner = await accounts.FindByIdAsync(order.StoreOwnerId, ct);
                responses.Add(ToResponse(order, owner?.StoreName ?? "Store", null));
            }
            return Results.Created("/api/orders", responses);
        });
        customer.MapGet("/orders", async (ClaimsPrincipal user, IMarketplaceData data, IGlowCareData accounts, CancellationToken ct) =>
        {
            var orders = await data.ListOrdersAsync(customerId: user.UserId(), ct: ct);
            return Results.Ok(await Responses(orders, accounts, ct));
        });

        var delivery = api.MapGroup("/delivery").RequireAuthorization("DeliveryPersonnel");
        delivery.MapGet("/open-orders", async (ClaimsPrincipal user, IMarketplaceData data, IGlowCareData accounts, CancellationToken ct) =>
        {
            var courier = await accounts.FindByIdAsync(user.UserId(), ct);
            if (courier is null) return Endpoints.Fail([new("", "not_found")]);
            var orders = await data.ListOrdersAsync(unassignedOnly: true, ct: ct);
            var eligible = orders.Where(o => courier.CanDeliverNationwide || o.DestinationArea == courier.WorkingArea);
            var result = new List<object>();
            foreach (var order in eligible)
            {
                var owner = await accounts.FindByIdAsync(order.StoreOwnerId, ct);
                result.Add(new
                {
                    order.Id, status = order.Status.ToString(), storeName = owner?.StoreName ?? "Store",
                    area = order.DestinationArea, order.CreatedAt,
                    items = order.Items.Select(i => new { i.ProductName, i.Quantity }),
                    total = order.Items.Sum(i => i.UnitPrice * i.Quantity),
                });
            }
            return Results.Ok(result);
        });
        delivery.MapGet("/orders", async (ClaimsPrincipal user, IMarketplaceData data, IGlowCareData accounts, CancellationToken ct) =>
        {
            var orders = await data.ListOrdersAsync(deliveryPersonnelId: user.UserId(), ct: ct);
            return Results.Ok(await Responses(orders, accounts, ct));
        });
        delivery.MapGet("/dashboard", async (ClaimsPrincipal user, IGlowCareData accounts, IMarketplaceData data, CancellationToken ct) =>
        {
            var courier = await accounts.FindByIdAsync(user.UserId(), ct);
            var orders = await data.ListOrdersAsync(deliveryPersonnelId: user.UserId(), ct: ct);
            var reviews = await data.ListDeliveryReviewsAsync(user.UserId(), ct);
            return Results.Ok(new
            {
                completedDeliveries = orders.Count(o => o.Status == OrderStatus.Delivered),
                rating = reviews.Count == 0 ? 0m : Math.Round(reviews.Average(r => (decimal)r.Rating), 1),
                reviews = reviews.Select(r => new { r.Rating, r.Comment, r.CreatedAt }),
                workingArea = courier?.WorkingArea,
                courier?.CanDeliverNationwide,
            });
        });
        delivery.MapPost("/orders/{id:guid}/claim", async (Guid id, ClaimsPrincipal user, IGlowCareData accounts, IMarketplaceData data, CancellationToken ct) =>
        {
            var order = await data.FindOrderAsync(id, ct);
            var courier = await accounts.FindByIdAsync(user.UserId(), ct);
            if (order is null || courier is null) return Endpoints.Fail([new("", "not_found")]);
            if (order.Status != OrderStatus.AwaitingDelivery || (!courier.CanDeliverNationwide && courier.WorkingArea != order.DestinationArea))
                return Endpoints.Fail([new("", "order_unavailable")]);
            order.DeliveryPersonnelId = courier.Id;
            order.Status = OrderStatus.Assigned;
            order.Version = Guid.NewGuid();
            await data.SaveAsync(ct);
            var owner = await accounts.FindByIdAsync(order.StoreOwnerId, ct);
            return Results.Ok(ToResponse(order, owner?.StoreName ?? "Store", courier.Name));
        });
        delivery.MapPut("/orders/{id:guid}/location", async (Guid id, LocationRequest body, ClaimsPrincipal user, IMarketplaceData data, TimeProvider clock, CancellationToken ct) =>
        {
            if (!ValidEgyptCoordinates(body.Latitude, body.Longitude)) return Endpoints.Fail([new("", "invalid_location")]);
            var order = await data.FindOrderAsync(id, ct);
            if (order is null || order.DeliveryPersonnelId != user.UserId() || order.Status != OrderStatus.Assigned)
                return Endpoints.Fail([new("", "not_found")]);
            order.CurrentLatitude = body.Latitude;
            order.CurrentLongitude = body.Longitude;
            order.LocationUpdatedAt = clock.GetUtcNow();
            order.Version = Guid.NewGuid();
            await data.SaveAsync(ct);
            return Results.NoContent();
        });
        delivery.MapPost("/orders/{id:guid}/delivered", async (Guid id, ClaimsPrincipal user, IMarketplaceData data, TimeProvider clock, CancellationToken ct) =>
        {
            var order = await data.FindOrderAsync(id, ct);
            if (order is null || order.DeliveryPersonnelId != user.UserId() || order.Status != OrderStatus.Assigned)
                return Endpoints.Fail([new("", "not_found")]);
            order.Status = OrderStatus.Delivered;
            order.DeliveredAt = clock.GetUtcNow();
            order.Version = Guid.NewGuid();
            await data.SaveAsync(ct);
            return Results.NoContent();
        });

        api.MapGet("/orders/{id:guid}/messages", async (Guid id, ClaimsPrincipal user, IMarketplaceData data, CancellationToken ct) =>
        {
            var order = await data.FindOrderAsync(id, ct);
            if (!CanChat(order, user.UserId())) return Endpoints.Fail([new("", "not_found")]);
            var messages = await data.ListChatMessagesAsync(id, ct);
            return Results.Ok(messages.Select(m => new { m.Id, m.SenderId, m.Message, m.CreatedAt }));
        }).RequireAuthorization();
        api.MapPost("/orders/{id:guid}/messages", async (Guid id, ChatRequest body, ClaimsPrincipal user, IMarketplaceData data, TimeProvider clock, CancellationToken ct) =>
        {
            var message = body.Message?.Trim();
            if (string.IsNullOrWhiteSpace(message) || message.Length > 2000)
                return Endpoints.Fail([new("message", "invalid_message")]);
            var order = await data.FindOrderAsync(id, ct);
            if (!CanChat(order, user.UserId())) return Endpoints.Fail([new("", "not_found")]);
            data.Add(new OrderChatMessage { OrderId = id, SenderId = user.UserId(), Message = message, CreatedAt = clock.GetUtcNow() });
            await data.SaveAsync(ct);
            return Results.NoContent();
        }).RequireAuthorization();
        customer.MapPost("/orders/{id:guid}/review", async (Guid id, ReviewRequest body, ClaimsPrincipal user, IMarketplaceData data, TimeProvider clock, CancellationToken ct) =>
        {
            if (body.Rating is < 1 or > 5 || body.Comment?.Trim().Length > 1000)
                return Endpoints.Fail([new("rating", "invalid_review")]);
            var order = await data.FindOrderAsync(id, ct);
            if (order is null || order.CustomerId != user.UserId() || order.Status != OrderStatus.Delivered || order.DeliveryPersonnelId is null)
                return Endpoints.Fail([new("", "not_found")]);
            var reviews = await data.ListDeliveryReviewsAsync(order.DeliveryPersonnelId.Value, ct);
            if (reviews.Any(r => r.OrderId == order.Id)) return Endpoints.Fail([new("", "already_reviewed")]);
            data.Add(new DeliveryReview
            {
                OrderId = order.Id,
                CustomerId = user.UserId(),
                DeliveryPersonnelId = order.DeliveryPersonnelId.Value,
                Rating = body.Rating,
                Comment = body.Comment?.Trim() ?? "",
                CreatedAt = clock.GetUtcNow(),
            });
            await data.SaveAsync(ct);
            return Results.NoContent();
        });
    }

    private static ProductResponse Product(MarketplaceProduct p) =>
        new(p.Id, p.StoreOwnerId, p.Name, p.NameAr, p.Category, p.CategoryAr, p.Description, p.DescriptionAr, p.Price, p.Quantity, p.LowStockThreshold, p.IsAvailable);

    private static List<Error> ValidateProduct(ProductRequest body)
    {
        var errors = new List<Error>();
        Required(errors, "name", body.Name, 200);
        Required(errors, "category", body.Category, 100);
        Required(errors, "description", body.Description, 2000);
        Optional(errors, "nameAr", body.NameAr, 200);
        Optional(errors, "categoryAr", body.CategoryAr, 100);
        Optional(errors, "descriptionAr", body.DescriptionAr, 2000);
        if (body.Price is <= 0 or > 1_000_000) errors.Add(new("price", "invalid_value"));
        if (body.Quantity is < 0 or > 1_000_000) errors.Add(new("quantity", "invalid_value"));
        if (body.LowStockThreshold is < 0 or > 1_000_000) errors.Add(new("lowStockThreshold", "invalid_value"));
        return errors;
    }

    private static List<Error> ValidateCheckout(CheckoutRequest body, GlowCareOptions options)
    {
        var errors = new List<Error>();
        Required(errors, "destinationAddress", body.DestinationAddress, 1000);
        if (!options.Areas.Any(a => a.Code == body.DestinationArea)) errors.Add(new("destinationArea", "invalid_area"));
        ValidatePhone(errors, "phoneNumber", body.PhoneNumber, required: true);
        ValidatePhone(errors, "additionalPhoneNumber", body.AdditionalPhoneNumber, required: false);
        if (body.Items is null || body.Items.Count == 0 || body.Items.Count > 30 || body.Items.Any(i => i.Quantity is < 1 or > 100))
            errors.Add(new("items", "invalid_items"));
        if (body.DestinationLatitude.HasValue != body.DestinationLongitude.HasValue
            || (body.DestinationLatitude is { } lat && body.DestinationLongitude is { } lon && !ValidEgyptCoordinates(lat, lon)))
            errors.Add(new("destinationLatitude", "invalid_location"));
        return errors;
    }

    private static void Required(List<Error> errors, string field, string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value)) errors.Add(new(field, "required"));
        else if (value.Trim().Length > max) errors.Add(new(field, "too_long"));
    }

    private static void Optional(List<Error> errors, string field, string? value, int max)
    {
        if (value is not null && value.Trim().Length > max) errors.Add(new(field, "too_long"));
    }

    private static void ValidatePhone(List<Error> errors, string field, string? value, bool required)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            if (required) errors.Add(new(field, "required"));
            return;
        }
        var digits = value.Count(char.IsDigit);
        if (digits < 7 || digits > 15 || value.Any(c => !char.IsDigit(c) && c is not '+' and not ' ' and not '-' and not '(' and not ')'))
            errors.Add(new(field, "invalid_phone"));
    }

    private static string Clean(string? value, string? fallback) => (string.IsNullOrWhiteSpace(value) ? fallback : value)!.Trim();
    private static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static bool ValidEgyptCoordinates(decimal lat, decimal lon) => lat is >= 21.5m and <= 31.9m && lon is >= 24.5m and <= 37.5m;
    private static bool CanChat(MarketplaceOrder? order, Guid userId) =>
        order is not null && (order.CustomerId == userId || order.DeliveryPersonnelId == userId);

    private static OrderResponse ToResponse(MarketplaceOrder order, string storeName, string? courierName)
    {
        var items = order.Items.Select(i => new OrderItemResponse(i.ProductId, i.ProductName, i.UnitPrice, i.Quantity)).ToList();
        return new OrderResponse(order.Id, order.Status.ToString(), storeName, courierName, order.DestinationAddress,
            order.DestinationArea, order.PhoneNumber, order.AdditionalPhoneNumber, order.PaymentMethod,
            order.DestinationLatitude, order.DestinationLongitude, order.CurrentLatitude, order.CurrentLongitude,
            order.CreatedAt, order.DeliveredAt, items, items.Sum(i => i.UnitPrice * i.Quantity));
    }

    private static async Task<IReadOnlyList<OrderResponse>> Responses(IReadOnlyList<MarketplaceOrder> orders, IGlowCareData accounts, CancellationToken ct)
    {
        var responses = new List<OrderResponse>();
        foreach (var order in orders)
        {
            var owner = await accounts.FindByIdAsync(order.StoreOwnerId, ct);
            var courier = order.DeliveryPersonnelId is { } id ? await accounts.FindByIdAsync(id, ct) : null;
            responses.Add(ToResponse(order, owner?.StoreName ?? "Store", courier?.Name));
        }
        return responses;
    }
}
