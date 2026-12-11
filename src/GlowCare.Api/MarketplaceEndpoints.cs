using System.Globalization;
using System.Security.Claims;
using GlowCare.Core;
using Microsoft.Extensions.Options;

namespace GlowCare.Api;

/// <summary>Payload for creating or updating a store product.</summary>
public sealed record ProductRequest(string? Name, string? NameAr, string? Brand, string? Category, string? CategoryAr, string? Description, string? DescriptionAr, decimal Price, int Quantity, int LowStockThreshold, DateTimeOffset? ExpiryDate);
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
public sealed record ProductReviewRequest(Guid ProductId, int Rating, string? Comment);
public sealed record StoreReviewRequest(int Rating, string? Comment);
public sealed record CancellationRequest(string? Reason);
public sealed record AdminCancellationRequest(decimal? RefundAmount, string? DeliveryFeeResponsibility);
public sealed record DeliveryResolutionRequest(string? Status, string? Note, decimal? RefundAmount, string? DeliveryFeeResponsibility);
public sealed record OrderStatusRequest(string? Status, string? Note);
/// <summary>Store-wide default and optional area-specific delivery pricing.</summary>
public sealed record DeliveryAreaFeeRequest(string? AreaCode, decimal Fee, int EstimatedDeliveryMinutes);
public sealed record StoreDeliverySettingsRequest(decimal DefaultFee, int DefaultEstimatedDeliveryMinutes, IReadOnlyList<DeliveryAreaFeeRequest>? AreaFees);
public sealed record AlternativeProposalRequest(Guid UnavailableProductId, Guid AlternativeProductId);

/// <summary>Product inventory visible to a store owner or customer.</summary>
public sealed record ProductResponse(Guid Id, Guid StoreOwnerId, string Name, string NameAr, string Brand, string Category, string CategoryAr, string Description, string DescriptionAr, decimal Price, int Quantity, int LowStockThreshold, DateTimeOffset? ExpiryDate, bool IsAvailable, IReadOnlyList<ProductImageResponse> Images);
/// <summary>Order line stored with its purchase-time name and price.</summary>
public sealed record OrderItemResponse(Guid ProductId, string ProductName, decimal UnitPrice, int Quantity);
/// <summary>Full order details for its customer or assigned courier.</summary>
public sealed record OrderResponse(Guid Id, string Status, string StoreName, string? CourierName, string DestinationAddress, string DestinationArea, string PhoneNumber, string? AdditionalPhoneNumber, string PaymentMethod, decimal? DestinationLatitude, decimal? DestinationLongitude, decimal? CurrentLatitude, decimal? CurrentLongitude, DateTimeOffset CreatedAt, DateTimeOffset? DeliveredAt, DateTimeOffset? CompletedAt, Guid? CancelledBy, DateTimeOffset? CancelledAt, string? CancellationReason, decimal? RefundAmount, string? DeliveryFeeResponsibility, string? DeliveryExceptionReason, DateTimeOffset? DeliveryExceptionAt, DateTimeOffset? ReturnToStoreAt, string DeliveryResolutionStatus, string? DeliveryResolutionNote, DateTimeOffset? DeliveryResolutionAt, IReadOnlyList<OrderItemResponse> Items, decimal Subtotal, decimal DeliveryFee, int EstimatedDeliveryTimeMinutes, decimal Total, IReadOnlyList<OrderStatusHistoryResponse> Timeline);
public sealed record DeliveryFeeQuote(Guid StoreOwnerId, decimal Fee, int EstimatedDeliveryMinutes);
public sealed record OrderStatusHistoryResponse(string Status, Guid? ChangedBy, string Note, DateTimeOffset ChangedAt);

public static class MarketplaceEndpoints
{
    private const int MaxProductImages = 5;
    private const long MaxProductImageBytes = 5 * 1024 * 1024;
    private static readonly byte[] PngSignature = [137, 80, 78, 71, 13, 10, 26, 10];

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
                items = o.Items.Select(i => new { i.ProductId, i.ProductName, i.Quantity, i.UnitPrice }),
                subtotal = o.Items.Sum(i => i.UnitPrice * i.Quantity),
                o.DeliveryFee, o.EstimatedDeliveryTimeMinutes,
                total = o.Items.Sum(i => i.UnitPrice * i.Quantity) + o.DeliveryFee,
                timeline = o.StatusHistory.OrderBy(h => h.ChangedAt).Select(h => new
                {
                    status = h.Status.ToString(), h.ChangedBy, h.Note, h.ChangedAt,
                }),
            }));
        });
        store.MapPost("/orders/{id:guid}/status", async (
            Guid id, OrderStatusRequest body, ClaimsPrincipal user, IMarketplaceData data,
            TimeProvider clock, CancellationToken ct) =>
        {
            if (!Enum.TryParse<OrderStatus>(body.Status, ignoreCase: true, out var status)
                || status is not (OrderStatus.Confirmed or OrderStatus.Preparing or OrderStatus.ReadyForPickup))
                return Endpoints.Fail([new("status", "invalid_order_status")]);
            var order = await data.FindOrderAsync(id, ct);
            if (order is null || order.StoreOwnerId != user.UserId()) return Endpoints.Fail([new("", "not_found")]);
            if (order.Status is OrderStatus.Delivered or OrderStatus.Completed or OrderStatus.DeliveryFailed or OrderStatus.ReturnedToStore)
                return Endpoints.Fail([new("", "order_unavailable")]);
            if (status == OrderStatus.Confirmed && order.Status != OrderStatus.Confirmed
                || status == OrderStatus.Preparing && order.Status != OrderStatus.Confirmed
                || status == OrderStatus.ReadyForPickup && order.Status != OrderStatus.Preparing)
                return Endpoints.Fail([new("", "order_unavailable")]);
            AddStatus(order, status, user.UserId(), CleanStatusNote(body.Note, status), clock.GetUtcNow());
            await data.SaveAsync(ct);
            return Results.NoContent();
        });
        store.MapGet("/alerts", async (ClaimsPrincipal user, IMarketplaceData data, CancellationToken ct) =>
            Results.Ok((await data.ListStoreAlertsAsync(user.UserId(), ct)).Select(a => new
            {
                a.Id, type = a.Type.ToString(), a.OrderId, a.Message, a.IsRead, a.CreatedAt,
            })));
        store.MapPost("/alerts/{id:guid}/read", async (Guid id, ClaimsPrincipal user, IMarketplaceData data, CancellationToken ct) =>
        {
            var alert = (await data.ListStoreAlertsAsync(user.UserId(), ct)).FirstOrDefault(a => a.Id == id);
            if (alert is null) return Endpoints.Fail([new("", "not_found")]);
            alert.IsRead = true;
            alert.Version = Guid.NewGuid();
            await data.SaveAsync(ct);
            return Results.NoContent();
        });
        store.MapPost("/orders/{id:guid}/alternative", async (
            Guid id, AlternativeProposalRequest body, ClaimsPrincipal user, IMarketplaceData data,
            TimeProvider clock, CancellationToken ct) =>
        {
            var order = await data.FindOrderAsync(id, ct);
            if (order is null || order.StoreOwnerId != user.UserId())
                return Endpoints.Fail([new("", "not_found")]);
            if (!order.Items.Any(i => i.ProductId == body.UnavailableProductId))
                return Endpoints.Fail([new("unavailableProductId", "not_found")]);
            var alternative = await data.FindProductAsync(body.AlternativeProductId, ct);
            if (alternative is null || alternative.StoreOwnerId != user.UserId() || !alternative.IsAvailable || alternative.Quantity < 1)
                return Endpoints.Fail([new("alternativeProductId", "stock_unavailable")]);
            data.Add(new MarketplaceAlternativeProposal
            {
                OrderId = order.Id,
                StoreOwnerId = user.UserId(),
                CustomerId = order.CustomerId,
                UnavailableProductId = body.UnavailableProductId,
                AlternativeProductId = body.AlternativeProductId,
                Status = AlternativeProposalStatus.Proposed,
                CreatedAt = clock.GetUtcNow(),
            });
            await data.SaveAsync(ct);
            return Results.NoContent();
        });
        store.MapGet("/delivery-settings", async (ClaimsPrincipal user, IGlowCareData accounts, CancellationToken ct) =>
        {
            var store = await accounts.FindByIdAsync(user.UserId(), ct);
            if (store is null) return Endpoints.Fail([new("", "not_found")]);
            return Results.Ok(new
            {
                store.DefaultDeliveryFee,
                store.DefaultDeliveryTimeMinutes,
                areaFees = store.DeliveryFees.Select(f => new
                {
                    f.AreaCode, f.Fee, f.EstimatedDeliveryMinutes,
                }),
            });
        });
        store.MapPut("/delivery-settings", async (
            StoreDeliverySettingsRequest body, ClaimsPrincipal user, IGlowCareData accounts,
            IOptions<GlowCareOptions> options, CancellationToken ct) =>
        {
            var errors = new List<Error>();
            if (body.DefaultFee is < 0 or > 100000) errors.Add(new("defaultFee", "invalid_value"));
            if (body.DefaultEstimatedDeliveryMinutes is < 1 or > 10080) errors.Add(new("defaultEstimatedDeliveryMinutes", "invalid_value"));
            if (body.AreaFees is not null)
            {
                if (body.AreaFees.Select(f => f.AreaCode).Distinct(StringComparer.OrdinalIgnoreCase).Count() != body.AreaFees.Count)
                    errors.Add(new("areaFees", "duplicate_item"));
                foreach (var fee in body.AreaFees)
                {
                    if (string.IsNullOrWhiteSpace(fee.AreaCode) || !options.Value.Areas.Any(a => a.Code == fee.AreaCode))
                        errors.Add(new("areaFees", "invalid_area"));
                    if (fee.Fee is < 0 or > 100000) errors.Add(new("areaFees", "invalid_value"));
                    if (fee.EstimatedDeliveryMinutes is < 1 or > 10080) errors.Add(new("areaFees", "invalid_value"));
                }
            }
            if (errors.Count > 0) return Endpoints.Fail(errors);

            var store = await accounts.FindByIdAsync(user.UserId(), ct);
            if (store is null) return Endpoints.Fail([new("", "not_found")]);
            store.DefaultDeliveryFee = body.DefaultFee;
            store.DefaultDeliveryTimeMinutes = body.DefaultEstimatedDeliveryMinutes;
            store.DeliveryFees.Clear();
            foreach (var fee in body.AreaFees ?? [])
            {
                store.DeliveryFees.Add(new StoreAreaDeliveryFee
                {
                    StoreOwnerId = store.Id,
                    AreaCode = fee.AreaCode!.Trim(),
                    Fee = fee.Fee,
                    EstimatedDeliveryMinutes = fee.EstimatedDeliveryMinutes,
                });
            }
            store.Version = Guid.NewGuid();
            await accounts.SaveAsync(ct);
            return Results.NoContent();
        });
        store.MapPost("/products", async (ProductRequest body, ClaimsPrincipal user, IMarketplaceData data, CancellationToken ct) =>
        {
            var errors = ValidateProduct(body);
            if (errors.Count > 0) return Endpoints.Fail(errors);
            var product = NewProduct(body, user.UserId());
            data.Add(product);
            await data.SaveAsync(ct);
            return Results.Created($"/api/store/products/{product.Id}", Product(product));
        });
        store.MapPost("/products/with-images", async (
            HttpRequest request, ClaimsPrincipal user, IMarketplaceData data, IDocumentStorage storage, CancellationToken ct) =>
        {
            if (!request.HasFormContentType) return Endpoints.Fail([new("", "bad_request")]);
            var form = await request.ReadFormAsync(ct);
            if (form.Files.Any(file => file.Name != "images"))
                return Endpoints.Fail([new("images", "unexpected_file")]);
            var body = ReadProductRequest(form);
            var errors = ValidateProduct(body);
            if (errors.Count > 0) return Endpoints.Fail(errors);
            var (uploads, imageErrors) = await ReadProductImagesAsync(form.Files.GetFiles("images"), 0, ct);
            if (imageErrors.Count > 0) return Endpoints.Fail(imageErrors);

            var product = NewProduct(body, user.UserId());
            var images = await SaveProductImagesAsync(product.Id, uploads, storage, ct);
            product.Images.AddRange(images);
            data.Add(product);
            await SaveWithImageCleanupAsync(data, storage, images, ct);
            return Results.Created($"/api/store/products/{product.Id}", Product(product));
        });
        store.MapPost("/products/{id:guid}/images", async (
            Guid id, HttpRequest request, ClaimsPrincipal user, IMarketplaceData data, IDocumentStorage storage, CancellationToken ct) =>
        {
            if (!request.HasFormContentType) return Endpoints.Fail([new("", "bad_request")]);
            var product = await data.FindProductAsync(id, ct);
            if (product is null || product.StoreOwnerId != user.UserId())
                return Endpoints.Fail([new("", "not_found")]);

            var form = await request.ReadFormAsync(ct);
            if (form.Files.Any(file => file.Name != "images"))
                return Endpoints.Fail([new("images", "unexpected_file")]);
            var files = form.Files.GetFiles("images");
            if (files.Count == 0) return Endpoints.Fail([new("images", "required")]);
            var (uploads, errors) = await ReadProductImagesAsync(files, product.Images.Count, ct);
            if (errors.Count > 0) return Endpoints.Fail(errors);

            var images = await SaveProductImagesAsync(product.Id, uploads, storage, ct);
            product.Images.AddRange(images);
            product.Version = Guid.NewGuid();
            await SaveWithImageCleanupAsync(data, storage, images, ct);
            return Results.Ok(Product(product));
        });
        api.MapGet("/products/{productId:guid}/images/{imageId:guid}", async (
            Guid productId, Guid imageId, ClaimsPrincipal user, IMarketplaceData data, IDocumentStorage storage, CancellationToken ct) =>
        {
            var product = await data.FindProductAsync(productId, ct);
            var image = product?.Images.FirstOrDefault(item => item.Id == imageId);
            if (product is null || image is null) return Results.NotFound();
            var canView = user.HasClaim("operate", "true")
                && (user.IsInRole(nameof(Role.Customer))
                    || user.IsInRole(nameof(Role.StoreOwner)) && product.StoreOwnerId == user.UserId());
            if (!canView) return Results.NotFound();
            var content = await storage.ReadAsync(image.StorageKey, ct);
            return Results.File(content, image.ContentType);
        }).RequireAuthorization();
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
            product.Brand = body.Brand?.Trim() ?? "";
            product.Description = body.Description!.Trim();
            product.DescriptionAr = Clean(body.DescriptionAr, body.Description);
            product.Price = body.Price;
            product.Quantity = body.Quantity;
            product.LowStockThreshold = body.LowStockThreshold;
            product.ExpiryDate = body.ExpiryDate;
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
                if (product is null || !product.IsAvailable || (product.ExpiryDate.HasValue && product.ExpiryDate.Value <= clock.GetUtcNow()))
                    return Endpoints.Fail([new("items", "stock_unavailable")]);
                if (product.Quantity < line.Quantity)
                    return Endpoints.Fail([new("items", "stock_unavailable")]);
                var owner = await accounts.FindByIdAsync(product.StoreOwnerId, ct);
                if (owner is null || !owner.CanOperate)
                    return Endpoints.Fail([new("items", "store_unavailable")]);
                products.Add((product, line.Quantity));
            }

            var now = clock.GetUtcNow();
            var orders = new List<MarketplaceOrder>();
            foreach (var group in products.GroupBy(x => x.Product.StoreOwnerId))
            {
                var owner = await accounts.FindByIdAsync(group.Key, ct);
                var areaFee = owner?.DeliveryFees.FirstOrDefault(f => f.AreaCode == body.DestinationArea);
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
                    DeliveryFee = areaFee?.Fee ?? owner?.DefaultDeliveryFee ?? 25m,
                    EstimatedDeliveryTimeMinutes = areaFee?.EstimatedDeliveryMinutes ?? owner?.DefaultDeliveryTimeMinutes ?? 60,
                };
                order.Items = group.Select(x => new MarketplaceOrderItem
                {
                    OrderId = order.Id,
                    ProductId = x.Product.Id,
                    ProductName = x.Product.Name,
                    UnitPrice = x.Product.Price,
                    Quantity = x.Quantity,
                }).ToList();
                AddStatus(order, OrderStatus.Confirmed, user.UserId(), "Order confirmed", now);
                orders.Add(order);
                data.Add(new StoreAlert
                {
                    StoreOwnerId = group.Key,
                    OrderId = order.Id,
                    Type = StoreAlertType.NewOrder,
                    Message = $"New order {order.Id}",
                    CreatedAt = now,
                });
                if (owner is not null)
                {
                    accounts.Add(new OutboxEmail
                    {
                        To = owner.Email,
                        Subject = "New GlowCare order",
                        Body = $"A new order {order.Id} was placed. Open GlowCare to prepare it.",
                        CreatedAt = now,
                        NextAttemptAt = now,
                    });
                }
            }

            foreach (var (product, quantity) in products)
            {
                product.Quantity -= quantity;
                product.IsAvailable = product.Quantity > 0;
                product.Version = Guid.NewGuid();
            }
            foreach (var order in orders) data.Add(order);
            await data.SaveAsync(ct);
            await accounts.SaveAsync(ct);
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
        customer.MapGet("/orders/{id:guid}/alternatives", async (
            Guid id, ClaimsPrincipal user, IMarketplaceData data, CancellationToken ct) =>
        {
            var order = await data.FindOrderAsync(id, ct);
            if (order is null || order.CustomerId != user.UserId()) return Endpoints.Fail([new("", "not_found")]);
            var proposals = await data.ListAlternativeProposalsAsync(orderId: id, customerId: user.UserId(), ct: ct);
            var result = new List<object>();
            foreach (var proposal in proposals)
            {
                var unavailable = await data.FindProductAsync(proposal.UnavailableProductId, ct);
                var alternative = await data.FindProductAsync(proposal.AlternativeProductId, ct);
                result.Add(new
                {
                    proposal.Id,
                    unavailableProductId = proposal.UnavailableProductId,
                    unavailableProductName = unavailable?.Name,
                    alternativeProductId = proposal.AlternativeProductId,
                    alternativeProductName = alternative?.Name,
                    alternativePrice = alternative?.Price,
                    status = proposal.Status.ToString(),
                    proposal.CreatedAt,
                    proposal.RespondedAt,
                });
            }
            return Results.Ok(result);
        });
        customer.MapPost("/orders/{id:guid}/alternatives/{proposalId:guid}/accept", async (
            Guid id, Guid proposalId, ClaimsPrincipal user, IMarketplaceData data,
            TimeProvider clock, CancellationToken ct) =>
        {
            var order = await data.FindOrderAsync(id, ct);
            var proposal = await data.FindAlternativeProposalAsync(proposalId, ct);
            if (order is null || order.CustomerId != user.UserId() || proposal is null
                || proposal.OrderId != id || proposal.CustomerId != user.UserId()
                || proposal.Status != AlternativeProposalStatus.Proposed)
                return Endpoints.Fail([new("", "order_unavailable")]);
            var alternative = await data.FindProductAsync(proposal.AlternativeProductId, ct);
            var unavailable = await data.FindProductAsync(proposal.UnavailableProductId, ct);
            var line = order.Items.FirstOrDefault(i => i.ProductId == proposal.UnavailableProductId);
            if (alternative is null || !alternative.IsAvailable || alternative.Quantity < (line?.Quantity ?? 1))
                return Endpoints.Fail([new("alternativeProductId", "stock_unavailable")]);
            if (line is null) return Endpoints.Fail([new("unavailableProductId", "not_found")]);

            alternative.Quantity -= line.Quantity;
            alternative.IsAvailable = alternative.Quantity > 0;
            alternative.Version = Guid.NewGuid();
            if (unavailable is not null)
            {
                unavailable.Quantity += line.Quantity;
                unavailable.IsAvailable = true;
                unavailable.Version = Guid.NewGuid();
            }
            line.ProductId = alternative.Id;
            line.ProductName = alternative.Name;
            line.UnitPrice = alternative.Price;
            proposal.Status = AlternativeProposalStatus.Accepted;
            proposal.RespondedAt = clock.GetUtcNow();
            proposal.Version = Guid.NewGuid();
            data.Add(new StoreAlert
            {
                StoreOwnerId = proposal.StoreOwnerId,
                OrderId = order.Id,
                Type = StoreAlertType.AlternativeAccepted,
                Message = "Customer accepted the proposed alternative",
                CreatedAt = clock.GetUtcNow(),
            });
            await data.SaveAsync(ct);
            return Results.NoContent();
        });
        customer.MapPost("/orders/{id:guid}/alternatives/{proposalId:guid}/decline", async (
            Guid id, Guid proposalId, ClaimsPrincipal user, IMarketplaceData data,
            TimeProvider clock, CancellationToken ct) =>
        {
            var order = await data.FindOrderAsync(id, ct);
            var proposal = await data.FindAlternativeProposalAsync(proposalId, ct);
            if (order is null || order.CustomerId != user.UserId() || proposal is null
                || proposal.OrderId != id || proposal.CustomerId != user.UserId()
                || proposal.Status != AlternativeProposalStatus.Proposed)
                return Endpoints.Fail([new("", "order_unavailable")]);
            proposal.Status = AlternativeProposalStatus.Declined;
            proposal.RespondedAt = clock.GetUtcNow();
            proposal.Version = Guid.NewGuid();
            data.Add(new StoreAlert
            {
                StoreOwnerId = proposal.StoreOwnerId,
                OrderId = order.Id,
                Type = StoreAlertType.AlternativeDeclined,
                Message = "Customer declined the proposed alternative",
                CreatedAt = clock.GetUtcNow(),
            });
            await data.SaveAsync(ct);
            return Results.NoContent();
        });
        customer.MapPost("/orders/{id:guid}/confirm-received", async (
            Guid id, ClaimsPrincipal user, IMarketplaceData data, TimeProvider clock, CancellationToken ct) =>
        {
            var order = await data.FindOrderAsync(id, ct);
            if (order is null || order.CustomerId != user.UserId() || order.Status != OrderStatus.Delivered)
                return Endpoints.Fail([new("", "order_unavailable")]);
            var now = clock.GetUtcNow();
            AddStatus(order, OrderStatus.Completed, user.UserId(), "Customer confirmed receipt", now);
            order.CompletedAt = now;
            await data.SaveAsync(ct);
            return Results.NoContent();
        });
        customer.MapPost("/orders/{id:guid}/cancel", async (
            Guid id, CancellationRequest body, ClaimsPrincipal user, IMarketplaceData data,
            TimeProvider clock, CancellationToken ct) =>
        {
            var reason = body.Reason?.Trim();
            if (string.IsNullOrWhiteSpace(reason) || reason.Length > 1000)
                return Endpoints.Fail([new("reason", "invalid_cancellation_reason")]);
            var order = await data.FindOrderAsync(id, ct);
            if (order is null || order.CustomerId != user.UserId())
                return Endpoints.Fail([new("", "not_found")]);
            if (order.Status is not (OrderStatus.Confirmed or OrderStatus.Preparing or OrderStatus.ReadyForPickup))
                return Endpoints.Fail([new("", "order_unavailable")]);
            foreach (var item in order.Items)
            {
                var product = await data.FindProductAsync(item.ProductId, ct);
                if (product is null) return Endpoints.Fail([new("items", "stock_unavailable")]);
                product.Quantity += item.Quantity;
                product.IsAvailable = true;
                product.Version = Guid.NewGuid();
            }
            var now = clock.GetUtcNow();
            order.CancelledBy = user.UserId();
            order.CancelledAt = now;
            order.CancellationReason = reason;
            AddStatus(order, OrderStatus.Cancelled, user.UserId(), "Customer cancelled the order", now);
            await data.SaveAsync(ct);
            return Results.NoContent();
        });
        customer.MapPost("/orders/{id:guid}/product-review", async (
            Guid id, ProductReviewRequest body, ClaimsPrincipal user, IMarketplaceData data,
            TimeProvider clock, CancellationToken ct) =>
        {
            if (body.Rating is < 1 or > 5 || body.Comment?.Trim().Length > 1000)
                return Endpoints.Fail([new("rating", "invalid_review")]);
            var order = await data.FindOrderAsync(id, ct);
            if (order is null || order.CustomerId != user.UserId() || order.Status != OrderStatus.Completed
                || !order.Items.Any(i => i.ProductId == body.ProductId))
                return Endpoints.Fail([new("", "order_unavailable")]);
            var reviews = await data.ListProductReviewsAsync(body.ProductId, ct);
            if (reviews.Any(r => r.OrderId == order.Id)) return Endpoints.Fail([new("", "already_reviewed")]);
            data.Add(new ProductReview
            {
                OrderId = order.Id,
                CustomerId = user.UserId(),
                StoreOwnerId = order.StoreOwnerId,
                ProductId = body.ProductId,
                Rating = body.Rating,
                Comment = body.Comment?.Trim() ?? "",
                CreatedAt = clock.GetUtcNow(),
            });
            await data.SaveAsync(ct);
            return Results.NoContent();
        });
        customer.MapPost("/orders/{id:guid}/store-review", async (
            Guid id, StoreReviewRequest body, ClaimsPrincipal user, IMarketplaceData data,
            TimeProvider clock, CancellationToken ct) =>
        {
            if (body.Rating is < 1 or > 5 || body.Comment?.Trim().Length > 1000)
                return Endpoints.Fail([new("rating", "invalid_review")]);
            var order = await data.FindOrderAsync(id, ct);
            if (order is null || order.CustomerId != user.UserId() || order.Status != OrderStatus.Completed)
                return Endpoints.Fail([new("", "order_unavailable")]);
            var reviews = await data.ListStoreReviewsAsync(order.StoreOwnerId, ct);
            if (reviews.Any(r => r.OrderId == order.Id)) return Endpoints.Fail([new("", "already_reviewed")]);
            data.Add(new StoreReview
            {
                OrderId = order.Id,
                CustomerId = user.UserId(),
                StoreOwnerId = order.StoreOwnerId,
                Rating = body.Rating,
                Comment = body.Comment?.Trim() ?? "",
                CreatedAt = clock.GetUtcNow(),
            });
            await data.SaveAsync(ct);
            return Results.NoContent();
        });
        customer.MapGet("/delivery-fees", async (
            string area, string? storeIds, IGlowCareData accounts, CancellationToken ct) =>
        {
            var ids = (storeIds ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(value => Guid.TryParse(value, out var id) ? id : Guid.Empty)
                .Where(id => id != Guid.Empty).Distinct().ToList();
            var quotes = new List<DeliveryFeeQuote>();
            foreach (var storeId in ids)
            {
                var store = await accounts.FindByIdAsync(storeId, ct);
                if (store is null || !store.CanOperate) continue;
                var overrideFee = store.DeliveryFees.FirstOrDefault(f => f.AreaCode == area);
                quotes.Add(new DeliveryFeeQuote(store.Id,
                    overrideFee?.Fee ?? store.DefaultDeliveryFee,
                    overrideFee?.EstimatedDeliveryMinutes ?? store.DefaultDeliveryTimeMinutes));
            }
            return Results.Ok(quotes);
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
                    subtotal = order.Items.Sum(i => i.UnitPrice * i.Quantity),
                    order.DeliveryFee, order.EstimatedDeliveryTimeMinutes,
                    total = order.Items.Sum(i => i.UnitPrice * i.Quantity) + order.DeliveryFee,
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
                completedDeliveries = orders.Count(o => o.Status is OrderStatus.Delivered or OrderStatus.Completed),
                rating = reviews.Count == 0 ? 0m : Math.Round(reviews.Average(r => (decimal)r.Rating), 1),
                reviews = reviews.Select(r => new { r.Rating, r.Comment, r.CreatedAt }),
                workingArea = courier?.WorkingArea,
                courier?.CanDeliverNationwide,
            });
        });
        delivery.MapPost("/orders/{id:guid}/claim", async (
            Guid id, ClaimsPrincipal user, IGlowCareData accounts, IMarketplaceData data,
            TimeProvider clock, CancellationToken ct) =>
        {
            var order = await data.FindOrderAsync(id, ct);
            var courier = await accounts.FindByIdAsync(user.UserId(), ct);
            if (order is null || courier is null) return Endpoints.Fail([new("", "not_found")]);
            if (order.Status != OrderStatus.ReadyForPickup || (!courier.CanDeliverNationwide && courier.WorkingArea != order.DestinationArea))
                return Endpoints.Fail([new("", "order_unavailable")]);
            order.DeliveryPersonnelId = courier.Id;
            AddStatus(order, OrderStatus.PickedUp, courier.Id, "Courier picked up the order", clock.GetUtcNow());
            await data.SaveAsync(ct);
            var owner = await accounts.FindByIdAsync(order.StoreOwnerId, ct);
            return Results.Ok(ToResponse(order, owner?.StoreName ?? "Store", courier.Name));
        });
        delivery.MapPut("/orders/{id:guid}/location", async (Guid id, LocationRequest body, ClaimsPrincipal user, IMarketplaceData data, TimeProvider clock, CancellationToken ct) =>
        {
            if (!ValidEgyptCoordinates(body.Latitude, body.Longitude)) return Endpoints.Fail([new("", "invalid_location")]);
            var order = await data.FindOrderAsync(id, ct);
            if (order is null || order.DeliveryPersonnelId != user.UserId()
                || order.Status is not (OrderStatus.PickedUp or OrderStatus.InTransit or OrderStatus.Arrived))
                return Endpoints.Fail([new("", "not_found")]);
            order.CurrentLatitude = body.Latitude;
            order.CurrentLongitude = body.Longitude;
            order.LocationUpdatedAt = clock.GetUtcNow();
            order.Version = Guid.NewGuid();
            await data.SaveAsync(ct);
            return Results.NoContent();
        });
        delivery.MapPost("/orders/{id:guid}/status", async (
            Guid id, OrderStatusRequest body, ClaimsPrincipal user, IMarketplaceData data,
            TimeProvider clock, CancellationToken ct) =>
        {
            if (!Enum.TryParse<OrderStatus>(body.Status, ignoreCase: true, out var status)
                || status is not (OrderStatus.PickedUp or OrderStatus.InTransit or OrderStatus.Arrived
                    or OrderStatus.Delivered or OrderStatus.DeliveryFailed or OrderStatus.ReturnedToStore))
                return Endpoints.Fail([new("status", "invalid_order_status")]);
            var order = await data.FindOrderAsync(id, ct);
            if (order is null || order.DeliveryPersonnelId != user.UserId())
                return Endpoints.Fail([new("", "not_found")]);
            if (order.Status is OrderStatus.Completed or OrderStatus.Delivered)
                return Endpoints.Fail([new("", "order_unavailable")]);
            if (!ValidCourierTransition(order.Status, status))
                return Endpoints.Fail([new("", "order_unavailable")]);
            var now = clock.GetUtcNow();
            var note = CleanStatusNote(body.Note, status);
            AddStatus(order, status, user.UserId(), note, now);
            if (status == OrderStatus.Delivered) order.DeliveredAt = now;
            if (status == OrderStatus.DeliveryFailed)
            {
                order.DeliveryExceptionReason = note;
                order.DeliveryExceptionAt = now;
            }
            if (status == OrderStatus.ReturnedToStore)
            {
                order.ReturnToStoreAt = now;
            }
            await data.SaveAsync(ct);
            return Results.NoContent();
        });
        delivery.MapPost("/orders/{id:guid}/delivered", async (Guid id, ClaimsPrincipal user, IMarketplaceData data, TimeProvider clock, CancellationToken ct) =>
        {
            var order = await data.FindOrderAsync(id, ct);
            if (order is null || order.DeliveryPersonnelId != user.UserId()
                || order.Status is not (OrderStatus.PickedUp or OrderStatus.InTransit or OrderStatus.Arrived))
                return Endpoints.Fail([new("", "not_found")]);
            AddStatus(order, OrderStatus.Delivered, user.UserId(), "Delivered to customer", clock.GetUtcNow());
            order.DeliveredAt = clock.GetUtcNow();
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
        var administrator = api.MapGroup("/admin").RequireAuthorization("Administrator");
        administrator.MapGet("/orders", async (
            string? area, string? status, DateTimeOffset? from, DateTimeOffset? to,
            IMarketplaceData data, IGlowCareData accounts, CancellationToken ct) =>
        {
            var orders = await data.ListOrdersAsync(ct: ct);
            if (!string.IsNullOrWhiteSpace(area))
                orders = orders.Where(o => o.DestinationArea.Contains(area.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
            if (Enum.TryParse<OrderStatus>(status, ignoreCase: true, out var parsedStatus))
                orders = orders.Where(o => o.Status == parsedStatus).ToList();
            if (from.HasValue) orders = orders.Where(o => o.CreatedAt >= from.Value).ToList();
            if (to.HasValue) orders = orders.Where(o => o.CreatedAt <= to.Value).ToList();
            var result = new List<object>();
            foreach (var order in orders)
            {
                var customer = await accounts.FindByIdAsync(order.CustomerId, ct);
                var store = await accounts.FindByIdAsync(order.StoreOwnerId, ct);
                var courier = order.DeliveryPersonnelId is { } courierId
                    ? await accounts.FindByIdAsync(courierId, ct) : null;
                result.Add(new
                {
                    order.Id,
                    status = order.Status.ToString(),
                    order.DestinationArea,
                    order.CreatedAt,
                    customer = customer?.Name ?? "Customer",
                    customerEmail = customer?.Email,
                    store = store?.StoreName ?? store?.Name ?? "Store",
                    courier = courier?.Name,
                    order.DeliveryFee,
                    total = order.Items.Sum(i => i.UnitPrice * i.Quantity) + order.DeliveryFee,
                    order.DeliveryExceptionReason,
                    deliveryResolutionStatus = order.DeliveryResolutionStatus.ToString(),
                });
            }
            return Results.Ok(result);
        });
        administrator.MapPut("/orders/{id:guid}/cancellation", async (
            Guid id, AdminCancellationRequest body, IMarketplaceData data, CancellationToken ct) =>
        {
            var errors = new List<Error>();
            if (body.RefundAmount is < 0 or > 100000) errors.Add(new("refundAmount", "invalid_value"));
            if (body.DeliveryFeeResponsibility is not null
                && body.DeliveryFeeResponsibility is not ("Customer" or "Store" or "GlowCare"))
                errors.Add(new("deliveryFeeResponsibility", "invalid_value"));
            if (errors.Count > 0) return Endpoints.Fail(errors);
            var order = await data.FindOrderAsync(id, ct);
            if (order is null) return Endpoints.Fail([new("", "not_found")]);
            order.RefundAmount = body.RefundAmount;
            order.DeliveryFeeResponsibility = body.DeliveryFeeResponsibility;
            order.Version = Guid.NewGuid();
            await data.SaveAsync(ct);
            return Results.NoContent();
        });
        administrator.MapPut("/orders/{id:guid}/delivery-resolution", async (
            Guid id, DeliveryResolutionRequest body, ClaimsPrincipal user, IMarketplaceData data,
            TimeProvider clock, CancellationToken ct) =>
        {
            if (!Enum.TryParse<DeliveryResolutionStatus>(body.Status, ignoreCase: true, out var resolution))
                return Endpoints.Fail([new("status", "invalid_value")]);
            if (body.RefundAmount is < 0 or > 100000)
                return Endpoints.Fail([new("refundAmount", "invalid_value")]);
            if (body.DeliveryFeeResponsibility is not null
                && body.DeliveryFeeResponsibility is not ("Customer" or "Store" or "GlowCare"))
                return Endpoints.Fail([new("deliveryFeeResponsibility", "invalid_value")]);
            var order = await data.FindOrderAsync(id, ct);
            if (order is null) return Endpoints.Fail([new("", "not_found")]);
            if (order.Status is not (OrderStatus.DeliveryFailed or OrderStatus.ReturnedToStore))
                return Endpoints.Fail([new("", "order_unavailable")]);
            var now = clock.GetUtcNow();
            order.DeliveryResolutionStatus = resolution;
            order.DeliveryResolutionNote = body.Note?.Trim() is { Length: > 0 } note
                ? (note.Length <= 1000 ? note : note[..1000])
                : null;
            order.DeliveryResolutionAt = now;
            order.DeliveryResolutionBy = user.UserId();
            if (body.RefundAmount is not null) order.RefundAmount = body.RefundAmount;
            if (body.DeliveryFeeResponsibility is not null) order.DeliveryFeeResponsibility = body.DeliveryFeeResponsibility;
            if (resolution == DeliveryResolutionStatus.ReturnedToStore)
            {
                AddStatus(order, OrderStatus.ReturnedToStore, user.UserId(),
                    order.DeliveryResolutionNote ?? "Administrator returned order to store", now);
                order.ReturnToStoreAt ??= now;
            }
            else if (resolution == DeliveryResolutionStatus.Cancelled)
            {
                order.CancelledBy = user.UserId();
                order.CancelledAt = now;
                order.CancellationReason = order.DeliveryResolutionNote ?? "Delivery exception cancelled";
                AddStatus(order, OrderStatus.Cancelled, user.UserId(), order.CancellationReason, now);
            }
            order.Version = Guid.NewGuid();
            await data.SaveAsync(ct);
            return Results.NoContent();
        });

        customer.MapPost("/orders/{id:guid}/review", async (Guid id, ReviewRequest body, ClaimsPrincipal user, IMarketplaceData data, TimeProvider clock, CancellationToken ct) =>
        {
            if (body.Rating is < 1 or > 5 || body.Comment?.Trim().Length > 1000)
                return Endpoints.Fail([new("rating", "invalid_review")]);
            var order = await data.FindOrderAsync(id, ct);
            if (order is null || order.CustomerId != user.UserId() || order.Status != OrderStatus.Completed || order.DeliveryPersonnelId is null)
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

    private static MarketplaceProduct NewProduct(ProductRequest body, Guid storeOwnerId) => new()
    {
        StoreOwnerId = storeOwnerId,
        Name = body.Name!.Trim(),
        NameAr = Clean(body.NameAr, body.Name),
        Category = body.Category!.Trim(),
        CategoryAr = Clean(body.CategoryAr, body.Category),
        Brand = body.Brand?.Trim() ?? "",
        Description = body.Description!.Trim(),
        DescriptionAr = Clean(body.DescriptionAr, body.Description),
        Price = body.Price,
        Quantity = body.Quantity,
        LowStockThreshold = body.LowStockThreshold,
        ExpiryDate = body.ExpiryDate,
        IsAvailable = body.Quantity > 0,
    };

    private static ProductRequest ReadProductRequest(IFormCollection form) => new(
        form["name"], form["nameAr"], form["brand"], form["category"], form["categoryAr"],
        form["description"], form["descriptionAr"],
        decimal.TryParse(form["price"], NumberStyles.Number, CultureInfo.InvariantCulture, out var price) ? price : -1,
        int.TryParse(form["quantity"], NumberStyles.Integer, CultureInfo.InvariantCulture, out var quantity) ? quantity : -1,
        int.TryParse(form["lowStockThreshold"], NumberStyles.Integer, CultureInfo.InvariantCulture, out var threshold) ? threshold : -1,
        DateTimeOffset.TryParse(form["expiryDate"], CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var expiry) ? expiry : null);

    private static ProductResponse Product(MarketplaceProduct p) =>
        new(p.Id, p.StoreOwnerId, p.Name, p.NameAr, p.Brand, p.Category, p.CategoryAr, p.Description, p.DescriptionAr, p.Price, p.Quantity, p.LowStockThreshold, p.ExpiryDate, p.IsAvailable,
            p.Images.Select(image => new ProductImageResponse(image.Id, $"/api/products/{p.Id}/images/{image.Id}")).ToList());

    private sealed record ProductImageUpload(byte[] Content, string ContentType);

    private static async Task<(List<ProductImageUpload> Uploads, List<Error> Errors)> ReadProductImagesAsync(
        IReadOnlyList<IFormFile> files, int existingCount, CancellationToken ct)
    {
        var uploads = new List<ProductImageUpload>();
        var errors = new List<Error>();
        if (existingCount + files.Count > MaxProductImages)
        {
            errors.Add(new("images", "too_many_files"));
            return (uploads, errors);
        }

        foreach (var file in files)
        {
            if (file.Length is <= 0 or > MaxProductImageBytes)
            {
                errors.Add(new("images", file.Length > MaxProductImageBytes ? "file_too_large" : "unsupported_file"));
                continue;
            }
            await using var buffer = new MemoryStream((int)file.Length);
            await file.CopyToAsync(buffer, ct);
            var content = buffer.ToArray();
            var contentType = DetectImageContentType(content);
            if (contentType is null)
                errors.Add(new("images", "unsupported_image"));
            else
                uploads.Add(new(content, contentType));
        }
        return (uploads, errors);
    }

    private static string? DetectImageContentType(byte[] content)
    {
        if (content.Length >= PngSignature.Length && content.AsSpan(0, PngSignature.Length).SequenceEqual(PngSignature))
            return "image/png";
        if (content.Length >= 3 && content[0] == 0xff && content[1] == 0xd8 && content[2] == 0xff)
            return "image/jpeg";
        if (content.Length >= 12 && content.AsSpan(0, 4).SequenceEqual("RIFF"u8)
            && content.AsSpan(8, 4).SequenceEqual("WEBP"u8))
            return "image/webp";
        return null;
    }

    private static async Task<List<MarketplaceProductImage>> SaveProductImagesAsync(
        Guid productId, IReadOnlyList<ProductImageUpload> uploads, IDocumentStorage storage, CancellationToken ct)
    {
        var images = new List<MarketplaceProductImage>();
        try
        {
            foreach (var upload in uploads)
            {
                images.Add(new MarketplaceProductImage
                {
                    ProductId = productId,
                    StorageKey = await storage.SaveAsync(upload.Content, ct),
                    ContentType = upload.ContentType,
                });
            }
            return images;
        }
        catch (Exception error)
        {
            await CleanupProductImagesAsync(storage, images, error);
            throw;
        }
    }

    private static async Task SaveWithImageCleanupAsync(
        IMarketplaceData data, IDocumentStorage storage, IReadOnlyList<MarketplaceProductImage> images, CancellationToken ct)
    {
        try
        {
            await data.SaveAsync(ct);
        }
        catch (Exception error)
        {
            await CleanupProductImagesAsync(storage, images, error);
            throw;
        }
    }

    private static async Task CleanupProductImagesAsync(
        IDocumentStorage storage, IReadOnlyList<MarketplaceProductImage> images, Exception originalError)
    {
        var cleanupErrors = new List<Exception>();
        foreach (var image in images)
        {
            try { await storage.DeleteAsync(image.StorageKey, CancellationToken.None); }
            catch (Exception error) { cleanupErrors.Add(error); }
        }
        if (cleanupErrors.Count > 0)
            throw new AggregateException("The product images could not be fully cleaned up after a failed save.", [originalError, .. cleanupErrors]);
    }

    private static List<Error> ValidateProduct(ProductRequest body)
    {
        var errors = new List<Error>();
        Required(errors, "name", body.Name, 200);
        Required(errors, "category", body.Category, 100);
        Required(errors, "description", body.Description, 2000);
        Optional(errors, "brand", body.Brand, 100);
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

    private static void AddStatus(MarketplaceOrder order, OrderStatus status, Guid? changedBy, string note, DateTimeOffset now)
    {
        order.Status = status;
        order.StatusHistory.Add(new OrderStatusHistory
        {
            OrderId = order.Id,
            Status = status,
            ChangedBy = changedBy,
            Note = note,
            ChangedAt = now,
        });
        order.Version = Guid.NewGuid();
    }

    private static string CleanStatusNote(string? note, OrderStatus status)
    {
        var value = note?.Trim();
        return string.IsNullOrWhiteSpace(value) ? status.ToString() : value.Length <= 1000 ? value : value[..1000];
    }

    private static bool ValidCourierTransition(OrderStatus current, OrderStatus next) => current switch
    {
        OrderStatus.PickedUp => next is OrderStatus.InTransit or OrderStatus.Arrived or OrderStatus.Delivered
            or OrderStatus.DeliveryFailed or OrderStatus.ReturnedToStore,
        OrderStatus.InTransit => next is OrderStatus.Arrived or OrderStatus.Delivered
            or OrderStatus.DeliveryFailed or OrderStatus.ReturnedToStore,
        OrderStatus.Arrived => next is OrderStatus.Delivered or OrderStatus.DeliveryFailed or OrderStatus.ReturnedToStore,
        OrderStatus.DeliveryFailed => next == OrderStatus.ReturnedToStore,
        _ => false,
    };

    private static OrderResponse ToResponse(MarketplaceOrder order, string storeName, string? courierName)
    {
        var items = order.Items.Select(i => new OrderItemResponse(i.ProductId, i.ProductName, i.UnitPrice, i.Quantity)).ToList();
        var subtotal = items.Sum(i => i.UnitPrice * i.Quantity);
        var timeline = order.StatusHistory
            .OrderBy(h => h.ChangedAt)
            .Select(h => new OrderStatusHistoryResponse(h.Status.ToString(), h.ChangedBy, h.Note, h.ChangedAt))
            .ToList();
        return new OrderResponse(order.Id, order.Status.ToString(), storeName, courierName, order.DestinationAddress,
            order.DestinationArea, order.PhoneNumber, order.AdditionalPhoneNumber, order.PaymentMethod,
            order.DestinationLatitude, order.DestinationLongitude, order.CurrentLatitude, order.CurrentLongitude,
            order.CreatedAt, order.DeliveredAt, order.CompletedAt, order.CancelledBy, order.CancelledAt,
            order.CancellationReason, order.RefundAmount, order.DeliveryFeeResponsibility,
            order.DeliveryExceptionReason, order.DeliveryExceptionAt, order.ReturnToStoreAt,
            order.DeliveryResolutionStatus.ToString(), order.DeliveryResolutionNote, order.DeliveryResolutionAt,
            items, subtotal, order.DeliveryFee,
            order.EstimatedDeliveryTimeMinutes, subtotal + order.DeliveryFee, timeline);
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
