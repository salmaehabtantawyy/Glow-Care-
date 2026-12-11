using System.Security.Claims;
using GlowCare.Core;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.Options;

namespace GlowCare.Api;

public sealed record LoginRequest(string? Email, string? Password);
public sealed record TokenRequest(string? Token);
public sealed record EmailRequest(string? Email);
public sealed record RejectRequest(string? Reason);
public sealed record SuspendRequest(string? Reason);
public sealed record DocumentExpiryRequest(DateTimeOffset? ExpiresAt);
public sealed record ComplaintResolutionRequest(string? Classification, string? Reply, string? Decision, decimal? RefundAmount, string? FeeResponsibility);
public sealed record ComplaintRequest(string? Type, string? Subject, string? Message, Guid? OrderId, Guid? ProductId);

public static class Endpoints
{
    public static Guid UserId(this ClaimsPrincipal user) => Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);

    private static object Me(Account a) => new
    {
        a.Id, a.Name, a.Email, role = a.Role.ToString(), approval = a.Approval.ToString(),
        a.RejectionReason, a.CanOperate, a.StoreName, a.WorkingArea, a.DeliveryAddress, a.CanDeliverNationwide,
        a.IsSuspended, a.SuspensionReason, a.SuspendedAt, a.ReactivatedAt,
    };

    private static object Registration(Account a) => new
    {
        a.Id, a.Name, a.Email, role = a.Role.ToString(), approval = a.Approval.ToString(),
        a.CreatedAt, a.StoreName, a.WorkingArea, a.DeliveryAddress, a.CanDeliverNationwide, a.VehicleDetails,
        a.IsSuspended, a.SuspensionReason, a.SuspendedAt,
        documents = a.Documents.Select(d => new { d.Id, type = d.Type.ToString(), d.FileName, d.Size, d.ExpiresAt }),
    };

    public static IResult Fail(IReadOnlyList<Error> errors)
    {
        var status = errors[0].Code switch
        {
            "invalid_credentials" => 401,
            "email_not_verified" or "forbidden" => 403,
            "not_found" => 404,
            "already_decided" or "already_reviewed" or "stock_unavailable" or "store_unavailable" or "order_unavailable" or "conflict" => 409,
            _ => 400,
        };
        return Results.Json(new { errors }, statusCode: status);
    }

    public static void MapGlowCare(this IEndpointRouteBuilder routes)
    {
        var api = routes.MapGroup("/api");

        api.MapGet("/config", (IOptions<GlowCareOptions> o, IWebHostEnvironment environment) => new
        {
            o.Value.MinPasswordLength, o.Value.MaxDocumentBytes, o.Value.MaxFilesPerDocumentType, o.Value.Areas,
            demoCatalogEnabled = environment.IsDevelopment(),
        });

        api.MapGet("/catalog", async (
            IGlowCareData accounts, IMarketplaceData inventory, IWebHostEnvironment environment,
            string? brand, decimal? minPrice, decimal? maxPrice, string? category, decimal? minStoreRating,
            TimeProvider clock, CancellationToken ct) =>
        {
            if (environment.IsDevelopment())
            {
                var stores = new List<DemoStore>();
                foreach (var seed in DemoCatalog.Stores)
                {
                    var owner = await accounts.FindByEmailAsync(DemoMarketplaceInitializer.EmailFor(seed.Slug), ct);
                    if (owner is null) continue;
                    var products = await inventory.ListProductsAsync(owner.Id, ct);
                    var enrichedProducts = new List<DemoProduct>();
                    foreach (var product in products)
                    {
                        var reviews = await inventory.ListProductReviewsAsync(product.Id, ct);
                        enrichedProducts.Add(Product(product) with
                        {
                            Rating = reviews.Count == 0 ? 0m : Math.Round(reviews.Average(r => (decimal)r.Rating), 1),
                            ReviewCount = reviews.Count,
                            Reviews = reviews.Select(r => new ProductReviewResponse(r.Rating, r.Comment, r.CreatedAt)).ToList(),
                        });
                    }
                    var storeReviews = await inventory.ListStoreReviewsAsync(owner.Id, ct);
                    stores.Add(seed with
                    {
                        Name = owner.StoreName ?? seed.Name,
                        Owner = owner.Name,
                        StoreOwnerId = owner.Id,
                        Rating = storeReviews.Count == 0 ? seed.Rating : Math.Round(storeReviews.Average(r => (decimal)r.Rating), 1),
                        ReviewCount = storeReviews.Count,
                        Reviews = storeReviews.Select(r => new StoreReviewResponse(r.Rating, r.Comment, r.CreatedAt)).ToList(),
                        Products = enrichedProducts,
                    });
                }
                var filteredDevelopmentStores = FilterStores(stores, brand, minPrice, maxPrice, category, minStoreRating);
                return Results.Ok(new DemoCatalogData(filteredDevelopmentStores, await DeliveryProfiles(accounts, inventory, ct)));
            }

            var activeStores = await accounts.ListApprovedStoreOwnersAsync(ct);
            var publicStores = new List<DemoStore>();
            foreach (var owner in activeStores)
            {
                var products = await inventory.ListProductsAsync(owner.Id, ct);
                var enrichedProducts = new List<DemoProduct>();
                foreach (var product in products)
                {
                    var reviews = await inventory.ListProductReviewsAsync(product.Id, ct);
                    enrichedProducts.Add(Product(product) with
                    {
                        Rating = reviews.Count == 0 ? 0m : Math.Round(reviews.Average(r => (decimal)r.Rating), 1),
                        ReviewCount = reviews.Count,
                        Reviews = reviews.Select(r => new ProductReviewResponse(r.Rating, r.Comment, r.CreatedAt)).ToList(),
                    });
                }
                var storeReviews = await inventory.ListStoreReviewsAsync(owner.Id, ct);
                publicStores.Add(new DemoStore(
                    Slug(owner.StoreName ?? owner.Name),
                    owner.StoreName ?? owner.Name,
                    owner.Name,
                    "Beauty products from this independent store.",
                    "منتجات تجميل من هذا المتجر المستقل.",
                    storeReviews.Count == 0 ? 0m : Math.Round(storeReviews.Average(r => (decimal)r.Rating), 1),
                    storeReviews.Count,
                    enrichedProducts,
                    owner.Id,
                    storeReviews.Select(r => new StoreReviewResponse(r.Rating, r.Comment, r.CreatedAt)).ToList()));
            }
            var filteredPublicStores = FilterStores(publicStores, brand, minPrice, maxPrice, category, minStoreRating);
            return Results.Ok(new DemoCatalogData(filteredPublicStores, await DeliveryProfiles(accounts, inventory, ct)));
        }).RequireAuthorization("Customer");

        api.MapPost("/complaints", async (
            ComplaintRequest body,
            ClaimsPrincipal user,
            IGlowCareData accounts,
            IMarketplaceData marketplace,
            TimeProvider clock,
            CancellationToken ct) =>
        {
            var errors = new List<Error>();
            var type = body.Type?.Trim();
            var subject = body.Subject?.Trim();
            var message = body.Message?.Trim();
            if (!Enum.TryParse<ComplaintType>(type, ignoreCase: true, out var complaintType))
                errors.Add(new("type", "invalid_complaint_type"));
            if (string.IsNullOrWhiteSpace(subject)) errors.Add(new("subject", "required"));
            else if (subject.Length > 160 || subject.Contains('\r') || subject.Contains('\n'))
                errors.Add(new("subject", "too_long"));
            if (string.IsNullOrWhiteSpace(message)) errors.Add(new("message", "required"));
            else if (message.Length < 10) errors.Add(new("message", "message_too_short"));
            else if (message.Length > 5000) errors.Add(new("message", "too_long"));
            if (body.OrderId is null) errors.Add(new("orderId", "required"));
            if (errors.Count > 0) return Fail(errors);

            var customer = await accounts.FindByIdAsync(user.UserId(), ct);
            if (customer is null) return Fail([new("", "not_found")]);
            var order = await marketplace.FindOrderAsync(body.OrderId!.Value, ct);
            if (order is null || order.CustomerId != user.UserId()) return Fail([new("orderId", "not_found")]);
            if (!Enum.TryParse<ComplaintType>(type, ignoreCase: true, out complaintType))
                return Fail([new("type", "invalid_complaint_type")]);
            if (complaintType == ComplaintType.Product)
            {
                if (body.ProductId is null || !order.Items.Any(i => i.ProductId == body.ProductId))
                    return Fail([new("productId", "not_found")]);
            }
            marketplace.Add(new MarketplaceComplaint
            {
                CustomerId = user.UserId(),
                OrderId = order.Id,
                ProductId = complaintType == ComplaintType.Product ? body.ProductId : null,
                StoreOwnerId = complaintType is ComplaintType.Store or ComplaintType.Product or ComplaintType.Order ? order.StoreOwnerId : null,
                DeliveryPersonnelId = complaintType == ComplaintType.Delivery ? order.DeliveryPersonnelId : null,
                Type = complaintType,
                Subject = subject!,
                Message = message!,
                CreatedAt = clock.GetUtcNow(),
                TargetAt = clock.GetUtcNow().AddHours(48),
                Status = ComplaintStatus.Open,
            });
            await marketplace.SaveAsync(ct);
            return Results.NoContent();
        }).RequireAuthorization("Customer");

        var auth = api.MapGroup("").RequireRateLimiting("auth");

        auth.MapPost("/register/customer", async (Credentials body, AccountService accounts, CancellationToken ct) =>
        {
            var r = await accounts.RegisterCustomerAsync(body, ct);
            return r.Ok ? Results.NoContent() : Fail(r.Errors);
        });

        auth.MapPost("/register/store", async (HttpRequest request, AccountService accounts, CancellationToken ct) =>
        {
            if (!request.HasFormContentType) return Fail([new("", "bad_request")]);
            var form = await request.ReadFormAsync(ct);
            var r = await accounts.RegisterStoreAsync(Read(form), form["storeName"], await UploadsAsync(form, ct), ct);
            return r.Ok ? Results.NoContent() : Fail(r.Errors);
        });

        auth.MapPost("/register/courier", async (HttpRequest request, AccountService accounts, CancellationToken ct) =>
        {
            if (!request.HasFormContentType) return Fail([new("", "bad_request")]);
            var form = await request.ReadFormAsync(ct);
            var r = await accounts.RegisterCourierAsync(Read(form), form["workingArea"], form["deliveryAddress"], form["vehicleDetails"],
                string.Equals(form["canDeliverNationwide"], "true", StringComparison.OrdinalIgnoreCase), await UploadsAsync(form, ct), ct);
            return r.Ok ? Results.NoContent() : Fail(r.Errors);
        });

        auth.MapPost("/verify", async (TokenRequest body, AccountService accounts, CancellationToken ct) =>
        {
            var r = await accounts.VerifyEmailAsync(body.Token, ct);
            return r.Ok ? Results.NoContent() : Fail(r.Errors);
        });

        auth.MapPost("/resend-verification", async (EmailRequest body, AccountService accounts, CancellationToken ct) =>
        {
            await accounts.ResendVerificationAsync(body.Email, ct);
            return Results.NoContent();
        });

        auth.MapPost("/login", async (LoginRequest body, AccountService accounts, HttpContext http, CancellationToken ct) =>
        {
            var r = await accounts.LogInAsync(body.Email, body.Password, ct);
            if (!r.Ok) return Fail(r.Errors);
            var identity = new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, r.Value!.Id.ToString()), new Claim(ClaimTypes.Role, r.Value.Role.ToString())],
                CookieAuthenticationDefaults.AuthenticationScheme);
            await http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));
            return Results.Ok(Me(r.Value));
        });

        api.MapPost("/logout", async (HttpContext http) =>
        {
            await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Results.NoContent();
        });

        api.MapGet("/me", async (ClaimsPrincipal user, IGlowCareData data, CancellationToken ct) =>
            Results.Ok(Me((await data.FindByIdAsync(user.UserId(), ct))!))).RequireAuthorization();

        var admin = api.MapGroup("/admin").RequireAuthorization("Administrator");

        admin.MapGet("/registrations", async (IGlowCareData data, CancellationToken ct) =>
            Results.Ok((await data.ListPendingApprovalsAsync(ct)).Select(Registration)));

        admin.MapGet("/accounts", async (IGlowCareData data, CancellationToken ct) =>
            Results.Ok((await data.ListAccountsAsync(ct: ct)).Select(a => new
            {
                a.Id, a.Name, a.Email, role = a.Role.ToString(), approval = a.Approval.ToString(),
                a.IsSuspended, a.SuspensionReason, a.SuspendedAt, a.ReactivatedAt,
                documents = a.Documents.Select(d => new { d.Id, type = d.Type.ToString(), d.FileName, d.ExpiresAt }),
            })));

        admin.MapPost("/accounts/{id:guid}/suspend", async (
            Guid id, SuspendRequest body, ClaimsPrincipal user, IGlowCareData data,
            TimeProvider clock, CancellationToken ct) =>
        {
            var reason = body.Reason?.Trim();
            if (string.IsNullOrWhiteSpace(reason) || reason.Length > 2000)
                return Fail([new("reason", "invalid_value")]);
            var account = await data.FindByIdAsync(id, ct);
            if (account is null) return Fail([new("", "not_found")]);
            account.IsSuspended = true;
            account.SuspensionReason = reason;
            account.SuspendedAt = clock.GetUtcNow();
            account.SuspendedBy = user.UserId();
            account.ReactivatedAt = null;
            account.ReactivatedBy = null;
            account.Version = Guid.NewGuid();
            await data.SaveAsync(ct);
            return Results.NoContent();
        });

        admin.MapPost("/accounts/{id:guid}/reactivate", async (
            Guid id, ClaimsPrincipal user, IGlowCareData data,
            TimeProvider clock, CancellationToken ct) =>
        {
            var account = await data.FindByIdAsync(id, ct);
            if (account is null) return Fail([new("", "not_found")]);
            account.IsSuspended = false;
            account.SuspensionReason = null;
            account.ReactivatedAt = clock.GetUtcNow();
            account.ReactivatedBy = user.UserId();
            account.Version = Guid.NewGuid();
            await data.SaveAsync(ct);
            return Results.NoContent();
        });

        admin.MapPut("/accounts/{id:guid}/documents/{documentId:guid}/expiry", async (
            Guid id, Guid documentId, DocumentExpiryRequest body, IGlowCareData data,
            TimeProvider clock, CancellationToken ct) =>
        {
            var account = await data.FindByIdAsync(id, ct);
            var document = account?.Documents.FirstOrDefault(d => d.Id == documentId);
            if (document is null) return Fail([new("", "not_found")]);
            document.ExpiresAt = body.ExpiresAt;
            if (body.ExpiresAt.HasValue && body.ExpiresAt.Value <= clock.GetUtcNow())
            {
                account!.IsSuspended = true;
                account.SuspensionReason = "Required document expired";
                account.SuspendedAt = clock.GetUtcNow();
            }
            account!.Version = Guid.NewGuid();
            await data.SaveAsync(ct);
            return Results.NoContent();
        });

        admin.MapGet("/complaints", async (IGlowCareData accounts, IMarketplaceData marketplace, CancellationToken ct) =>
        {
            var complaints = await marketplace.ListComplaintsAsync(ct);
            var result = new List<object>();
            foreach (var complaint in complaints)
            {
                var customer = await accounts.FindByIdAsync(complaint.CustomerId, ct);
                result.Add(new
                {
                    complaint.Id,
                    customer = customer?.Name ?? "Customer",
                    email = customer?.Email ?? "",
                    type = complaint.Type.ToString().ToLowerInvariant(),
                    complaint.Subject,
                    details = complaint.Message,
                    complaint.OrderId,
                    complaint.ProductId,
                    complaint.StoreOwnerId,
                    complaint.DeliveryPersonnelId,
                    complaint.CreatedAt,
                    complaint.TargetAt,
                    overdue = complaint.TargetAt < DateTimeOffset.UtcNow && complaint.Status is not (ComplaintStatus.Resolved or ComplaintStatus.Rejected),
                    status = complaint.Status.ToString(),
                    complaint.Classification,
                    reply = complaint.AdminReply,
                    complaint.Decision,
                    complaint.RefundAmount,
                    feeResponsibility = complaint.FeeResponsibility ?? complaint.DeliveryFeeResponsibility,
                });
            }
            return Results.Ok(result);
        });

        admin.MapPut("/complaints/{id:guid}", async (
            Guid id, ComplaintResolutionRequest body, ClaimsPrincipal user,
            IMarketplaceData marketplace, TimeProvider clock, CancellationToken ct) =>
        {
            var errors = new List<Error>();
            if (body.Classification is not null && (body.Classification.Length > 100 || body.Classification.Trim().Length == 0))
                errors.Add(new("classification", "invalid_value"));
            if (body.Reply is not null && (body.Reply.Length > 5000))
                errors.Add(new("reply", "invalid_value"));
            if (body.Decision is not null && body.Decision.Length > 100)
                errors.Add(new("decision", "invalid_value"));
            if (body.RefundAmount is < 0 or > 100000)
                errors.Add(new("refundAmount", "invalid_value"));
            if (body.FeeResponsibility is not null
                && body.FeeResponsibility is not ("Customer" or "Store" or "GlowCare"))
                errors.Add(new("feeResponsibility", "invalid_value"));
            if (errors.Count > 0) return Fail(errors);

            var complaint = await marketplace.FindComplaintAsync(id, ct);
            if (complaint is null) return Fail([new("", "not_found")]);
            complaint.Status = string.Equals(body.Decision, "Rejected", StringComparison.OrdinalIgnoreCase)
                ? ComplaintStatus.Rejected : ComplaintStatus.Resolved;
            complaint.Classification = body.Classification?.Trim();
            complaint.AdminReply = body.Reply?.Trim();
            complaint.Decision = body.Decision?.Trim();
            complaint.RefundAmount = body.RefundAmount;
            complaint.FeeResponsibility = body.FeeResponsibility;
            complaint.DeliveryFeeResponsibility = body.FeeResponsibility;
            complaint.ResolvedAt = clock.GetUtcNow();
            complaint.ResolvedBy = user.UserId();
            complaint.Version = Guid.NewGuid();
            await marketplace.SaveAsync(ct);
            return Results.NoContent();
        });

        admin.MapGet("/registrations/{id:guid}/documents/{documentId:guid}",
            async (Guid id, Guid documentId, IGlowCareData data, IDocumentStorage storage, CancellationToken ct) =>
            {
                var document = (await data.FindByIdAsync(id, ct))?.Documents.FirstOrDefault(d => d.Id == documentId);
                if (document is null) return Fail([new("", "not_found")]);
                // Always a download, so an uploaded file is never rendered inside the site.
                return Results.File(await storage.ReadAsync(document.StorageKey, ct), document.ContentType, document.FileName);
            });

        admin.MapPost("/registrations/{id:guid}/approve", async (Guid id, ClaimsPrincipal user, ApprovalService approvals, CancellationToken ct) =>
        {
            var r = await approvals.ApproveAsync(user.UserId(), id, ct);
            return r.Ok ? Results.NoContent() : Fail(r.Errors);
        });

        admin.MapPost("/registrations/{id:guid}/reject", async (Guid id, RejectRequest body, ClaimsPrincipal user, ApprovalService approvals, CancellationToken ct) =>
        {
            var r = await approvals.RejectAsync(user.UserId(), id, body.Reason, ct);
            return r.Ok ? Results.NoContent() : Fail(r.Errors);
        });

        api.MapFallback(() => Fail([new("", "not_found")]));
    }

    private static Credentials Read(IFormCollection form) => new(form["name"], form["email"], form["password"], form["language"]);

    private static DemoProduct Product(MarketplaceProduct p) =>
        new(p.Name, p.NameAr, p.Category, p.CategoryAr, p.Description, p.DescriptionAr, p.Price, p.Brand,
            p.Id, p.StoreOwnerId, p.Quantity, p.LowStockThreshold, p.IsAvailable,
            p.Images.Select(image => new ProductImageResponse(image.Id, $"/api/products/{p.Id}/images/{image.Id}")).ToList(),
            0m, 0, [], p.ExpiryDate);

    private static string Slug(string value) =>
        string.Join('-', value.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries));

    private static IReadOnlyList<DemoStore> FilterStores(
        IReadOnlyList<DemoStore> stores, string? brand, decimal? minPrice, decimal? maxPrice,
        string? category, decimal? minStoreRating)
    {
        var brandFilter = brand?.Trim();
        var categoryFilter = category?.Trim();
        return stores
            .Where(store => !minStoreRating.HasValue || store.Rating >= minStoreRating.Value)
            .Select(store =>
            {
                var products = store.Products
                    .Where(product => string.IsNullOrWhiteSpace(brandFilter)
                        || product.Brand.Contains(brandFilter, StringComparison.OrdinalIgnoreCase)
                        || product.Name.Contains(brandFilter, StringComparison.OrdinalIgnoreCase))
                    .Where(product => !minPrice.HasValue || product.Price >= minPrice.Value)
                    .Where(product => !maxPrice.HasValue || product.Price <= maxPrice.Value)
                    .Where(product => string.IsNullOrWhiteSpace(categoryFilter)
                        || product.Category.Contains(categoryFilter, StringComparison.OrdinalIgnoreCase)
                        || product.CategoryAr.Contains(categoryFilter, StringComparison.OrdinalIgnoreCase))
                    .ToList();
                return store with { Products = products };
            })
            .Where(store => store.Products.Count > 0)
            .ToList();
    }

    private static async Task<IReadOnlyList<DemoDeliveryPerson>> DeliveryProfiles(IGlowCareData accounts, IMarketplaceData marketplace, CancellationToken ct)
    {
        var profiles = new List<DemoDeliveryPerson>();
        foreach (var courier in await accounts.ListApprovedDeliveryPersonnelAsync(ct))
        {
            var orders = await marketplace.ListOrdersAsync(deliveryPersonnelId: courier.Id, ct: ct);
            var reviews = await marketplace.ListDeliveryReviewsAsync(courier.Id, ct);
            profiles.Add(new DemoDeliveryPerson(
                Slug(courier.Name), courier.Name,
                "Approved delivery partner serving customers in their delivery area.",
                "مندوب توصيل معتمد يخدم العملاء في نطاق التوصيل المحدد.",
                reviews.Count == 0 ? 0m : Math.Round(reviews.Average(r => (decimal)r.Rating), 1),
                orders.Count(o => o.Status is OrderStatus.Delivered or OrderStatus.Completed),
                reviews.Select(r => r.Comment).Where(c => !string.IsNullOrWhiteSpace(c)).ToList()));
        }
        return profiles;
    }

    private static async Task<List<Upload>> UploadsAsync(IFormCollection form, CancellationToken ct)
    {
        var uploads = new List<Upload>();
        foreach (var file in form.Files)
        {
            if (!Enum.TryParse<DocumentType>(file.Name, out var type) || !Enum.IsDefined(type)) continue;
            using var buffer = new MemoryStream();
            await file.CopyToAsync(buffer, ct);
            uploads.Add(new Upload(type, file.FileName, buffer.ToArray()));
        }
        return uploads;
    }
}
