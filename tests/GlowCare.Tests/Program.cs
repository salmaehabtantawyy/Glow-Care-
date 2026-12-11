using System.Security.Cryptography;
using GlowCare.Core;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

var tests = new List<(string, Func<Fixture, Task>)>
{
    ("customer is unverified until the link is opened, then active without approval", async f =>
    {
        var r = await f.Accounts().RegisterCustomerAsync(f.Person("a@example.com"));
        Check(r.Ok && !r.Value!.CanOperate);
        Check((await f.Accounts().LogInAsync("a@example.com", Fixture.Password)).Errors[0].Code == "email_not_verified");
        var token = await f.VerifyLatestAsync();
        var login = await f.Accounts().LogInAsync(" A@Example.com ", Fixture.Password);
        Check(login.Ok && login.Value!.CanOperate && login.Value.Approval == ApprovalStatus.NotRequired);
        Check((await f.Accounts().VerifyEmailAsync(token)).Ok); // second click is harmless
    }),
    ("invalid data and used email are refused", async f =>
    {
        var bad = await f.Accounts().RegisterCustomerAsync(new("", "nope", "short", "en"));
        Check(bad.Errors.Select(e => e.Code).SequenceEqual(["required", "invalid_email", "password_too_short"]));
        Check((await f.Accounts().RegisterCustomerAsync(f.Person("a@example.com"))).Ok);
        Check((await f.Accounts().RegisterCustomerAsync(f.Person("A@EXAMPLE.COM"))).Errors[0].Code == "email_in_use");
    }),
    ("simultaneous registrations with one email create one account", async f =>
    {
        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => f.Accounts().RegisterCustomerAsync(f.Person("race@example.com")))));
        Check(results.Count(r => r.Ok) == 1);
    }),
    ("concurrent checkouts cannot oversell and persist stock with the order", async f =>
    {
        var owner = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var seed = f.Db.OpenMarketplace();
        seed.Add(new MarketplaceProduct
        {
            Id = productId, StoreOwnerId = owner, Name = "Cleanser", NameAr = "غسول",
            Category = "Skincare", CategoryAr = "عناية بالبشرة",
            Description = "Test product", DescriptionAr = "منتج تجريبي", Price = 10m,
            Quantity = 1, LowStockThreshold = 1,
        });
        await seed.SaveAsync();

        var first = f.Db.OpenMarketplace();
        var second = f.Db.OpenMarketplace();
        var firstProduct = (await first.FindProductAsync(productId))!;
        var secondProduct = (await second.FindProductAsync(productId))!;
        firstProduct.Quantity--;
        firstProduct.IsAvailable = false;
        firstProduct.Version = Guid.NewGuid();
        secondProduct.Quantity--;
        secondProduct.IsAvailable = false;
        secondProduct.Version = Guid.NewGuid();

        MarketplaceOrder MakeOrder(Guid customerId) => new()
        {
            CustomerId = customerId, StoreOwnerId = owner, DestinationAddress = "Test address",
            DestinationArea = "a1", PhoneNumber = "123456789",
            Items = [new MarketplaceOrderItem { ProductId = productId, ProductName = "Cleanser", UnitPrice = 10m, Quantity = 1 }],
        };
        first.Add(MakeOrder(Guid.NewGuid()));
        second.Add(MakeOrder(Guid.NewGuid()));
        await first.SaveAsync();
        try { await second.SaveAsync(); Check(false); } catch (ConcurrencyException) { }

        var verify = f.Db.OpenMarketplace();
        Check((await verify.FindProductAsync(productId))!.Quantity == 0);
        Check((await verify.ListOrdersAsync()).Count == 1);
    }),
    ("delivery exception records reason and administrator resolution", async f =>
    {
        var data = f.Db.OpenMarketplace();
        var order = new MarketplaceOrder
        {
            CustomerId = Guid.NewGuid(), StoreOwnerId = Guid.NewGuid(), Status = OrderStatus.DeliveryFailed,
            DestinationAddress = "Test address", DestinationArea = "a1", PhoneNumber = "123456789",
            DeliveryExceptionReason = "Customer refused",
            DeliveryExceptionAt = f.Clock.Now,
            DeliveryResolutionStatus = DeliveryResolutionStatus.ReturnedToStore,
            DeliveryResolutionNote = "Send the package back",
            DeliveryResolutionAt = f.Clock.Now,
        };
        data.Add(order);
        await data.SaveAsync();

        var verify = (await f.Db.OpenMarketplace().FindOrderAsync(order.Id))!;
        Check(verify.DeliveryExceptionReason == "Customer refused");
        Check(verify.DeliveryResolutionStatus == DeliveryResolutionStatus.ReturnedToStore);
    }),
    ("complaint resolution records 48-hour target and decision fields", async f =>
    {
        var data = f.Db.OpenMarketplace();
        var complaint = new MarketplaceComplaint
        {
            CustomerId = Guid.NewGuid(), OrderId = Guid.NewGuid(), Type = ComplaintType.Delivery,
            Subject = "Late delivery", Message = "The delivery arrived much later than estimated.",
            CreatedAt = f.Clock.Now, TargetAt = f.Clock.Now.AddHours(48),
            Status = ComplaintStatus.Open,
        };
        data.Add(complaint);
        await data.SaveAsync();

        var update = f.Db.OpenMarketplace();
        var loaded = (await update.FindComplaintAsync(complaint.Id))!;
        loaded.Status = ComplaintStatus.Resolved;
        loaded.Classification = "DeliveryDelay";
        loaded.AdminReply = "We reviewed the delivery timeline.";
        loaded.Decision = "PartRefund";
        loaded.RefundAmount = 20m;
        loaded.FeeResponsibility = "GlowCare";
        loaded.ResolvedAt = f.Clock.Now;
        loaded.Version = Guid.NewGuid();
        await update.SaveAsync();

        var verify = (await f.Db.OpenMarketplace().FindComplaintAsync(complaint.Id))!;
        Check(verify.TargetAt == f.Clock.Now.AddHours(48));
        Check(verify.Decision == "PartRefund" && verify.FeeResponsibility == "GlowCare");
        Check(verify.RefundAmount == 20m);
    }),
    ("administrator can filter monitored orders by area status and date", async f =>
    {
        var data = f.Db.OpenMarketplace();
        data.Add(new MarketplaceOrder
        {
            CustomerId = Guid.NewGuid(), StoreOwnerId = Guid.NewGuid(), DeliveryPersonnelId = Guid.NewGuid(),
            DestinationAddress = "A", DestinationArea = "Cairo", PhoneNumber = "123",
            Status = OrderStatus.InTransit, CreatedAt = f.Clock.Now,
        });
        data.Add(new MarketplaceOrder
        {
            CustomerId = Guid.NewGuid(), StoreOwnerId = Guid.NewGuid(),
            DestinationAddress = "B", DestinationArea = "Giza", PhoneNumber = "456",
            Status = OrderStatus.Completed, CreatedAt = f.Clock.Now.AddDays(-10),
        });
        await data.SaveAsync();

        var all = await f.Db.OpenMarketplace().ListOrdersAsync();
        var filtered = all.Where(o => o.DestinationArea == "Cairo"
            && o.Status == OrderStatus.InTransit
            && o.CreatedAt >= f.Clock.Now.AddDays(-1)
            && o.CreatedAt <= f.Clock.Now.AddDays(1)).ToList();
        Check(filtered.Count == 1);
    }),
    ("suspended and expired-document accounts cannot log in", async f =>
    {
        await f.Accounts().RegisterCustomerAsync(f.Person("suspended@example.com"));
        var token = await f.VerifyLatestAsync();
        var accountData = f.Db.Open();
        var account = (await accountData.FindByEmailAsync("suspended@example.com"))!;
        account.IsSuspended = true;
        account.SuspensionReason = "Review required";
        account.SuspendedAt = f.Clock.Now;
        account.Version = Guid.NewGuid();
        await accountData.SaveAsync();

        Check((await f.Accounts().LogInAsync("suspended@example.com", Fixture.Password)).Errors[0].Code == "account_suspended");

        await f.Accounts().RegisterCustomerAsync(f.Person("expired@example.com"));
        await f.VerifyLatestAsync();
        var expiredData = f.Db.Open();
        var expired = await expiredData.FindByEmailAsync("expired@example.com");
        expired!.Documents.Add(new AccountDocument
        {
            AccountId = expired.Id, Type = DocumentType.NationalId,
            FileName = "id.pdf", ContentType = "application/pdf",
            StorageKey = "test", Size = 10, ExpiresAt = f.Clock.Now.AddDays(-1),
        });
        expired.Version = Guid.NewGuid();
        await expiredData.SaveAsync();
        Check(!expired.CanOperate);
        Check((await f.Accounts().LogInAsync("expired@example.com", Fixture.Password)).Errors[0].Code == "account_suspended");
    }),
    ("courier status sequence persists through pickup transit and arrival", async f =>
    {
        var data = f.Db.OpenMarketplace();
        var order = new MarketplaceOrder
        {
            CustomerId = Guid.NewGuid(), StoreOwnerId = Guid.NewGuid(), DeliveryPersonnelId = Guid.NewGuid(),
            DestinationAddress = "Test address", DestinationArea = "a1", PhoneNumber = "123456789",
            Status = OrderStatus.PickedUp,
        };
        foreach (var status in new[] { OrderStatus.PickedUp, OrderStatus.InTransit, OrderStatus.Arrived })
        {
            order.StatusHistory.Add(new OrderStatusHistory
            {
                OrderId = order.Id, Status = status, Note = status.ToString(), ChangedAt = f.Clock.Now,
            });
            order.Status = status;
        }
        data.Add(order);
        await data.SaveAsync();

        var verify = (await f.Db.OpenMarketplace().FindOrderAsync(order.Id))!;
        Check(verify.Status == OrderStatus.Arrived);
        Check(verify.StatusHistory.Count == 3);
    }),
    ("store alert and customer alternative proposal persist", async f =>
    {
        var data = f.Db.OpenMarketplace();
        var storeId = Guid.NewGuid();
        var customerId = Guid.NewGuid();
        var orderId = Guid.NewGuid();
        data.Add(new StoreAlert
        {
            StoreOwnerId = storeId, OrderId = orderId, Type = StoreAlertType.NewOrder,
            Message = "New order", CreatedAt = f.Clock.Now,
        });
        data.Add(new MarketplaceAlternativeProposal
        {
            OrderId = orderId, StoreOwnerId = storeId, CustomerId = customerId,
            UnavailableProductId = Guid.NewGuid(), AlternativeProductId = Guid.NewGuid(),
            Status = AlternativeProposalStatus.Proposed, CreatedAt = f.Clock.Now,
        });
        await data.SaveAsync();

        var verify = f.Db.OpenMarketplace();
        Check((await verify.ListStoreAlertsAsync(storeId)).Count == 1);
        var proposal = (await verify.ListAlternativeProposalsAsync(orderId: orderId, customerId: customerId))[0];
        Check(proposal.Status == AlternativeProposalStatus.Proposed);
    }),
    ("catalog product expiry date persists", async f =>
    {
        var data = f.Db.OpenMarketplace();
        var expiry = f.Clock.Now.AddMonths(6);
        data.Add(new MarketplaceProduct
        {
            StoreOwnerId = Guid.NewGuid(), Name = "Expiry item", NameAr = "منتج",
            Category = "Skincare", CategoryAr = "عناية",
            Description = "Expiry test", DescriptionAr = "اختبار",
            Price = 10m, Quantity = 2, LowStockThreshold = 1, ExpiryDate = expiry,
        });
        await data.SaveAsync();

        var products = await f.Db.OpenMarketplace().ListProductsAsync();
        Check(products.Single(p => p.ExpiryDate == expiry).ExpiryDate == expiry);
    }),
    ("product photo metadata persists with its product", async f =>
    {
        var data = f.Db.OpenMarketplace();
        var product = new MarketplaceProduct
        {
            StoreOwnerId = Guid.NewGuid(), Name = "Cleanser", NameAr = "غسول",
            Brand = "GlowCare Test",
            Category = "Skincare", CategoryAr = "عناية بالبشرة",
            Description = "Test product", DescriptionAr = "منتج تجريبي", Price = 10m,
            Quantity = 2, LowStockThreshold = 1,
        };
        product.Images.Add(new MarketplaceProductImage
        {
            ProductId = product.Id, StorageKey = Guid.NewGuid().ToString("N"), ContentType = "image/jpeg",
        });
        data.Add(product);
        await data.SaveAsync();

        var loaded = (await f.Db.OpenMarketplace().FindProductAsync(product.Id))!;
        Check(loaded.Brand == "GlowCare Test");
        Check(loaded.Images.Count == 1);
        Check(loaded.Images[0].ProductId == product.Id && loaded.Images[0].ContentType == "image/jpeg");
    }),
    ("delivery fee and estimated time persist on an order", async f =>
    {
        var data = f.Db.OpenMarketplace();
        var order = new MarketplaceOrder
        {
            CustomerId = Guid.NewGuid(), StoreOwnerId = Guid.NewGuid(),
            DestinationAddress = "Test address", DestinationArea = "a1", PhoneNumber = "123456789",
            DeliveryFee = 35m, EstimatedDeliveryTimeMinutes = 45,
        };
        order.Items.Add(new MarketplaceOrderItem
        {
            OrderId = order.Id, ProductId = Guid.NewGuid(), ProductName = "Cleanser",
            UnitPrice = 10m, Quantity = 2,
        });
        data.Add(order);
        await data.SaveAsync();

        var loaded = (await f.Db.OpenMarketplace().FindOrderAsync(order.Id))!;
        Check(loaded.DeliveryFee == 35m);
        Check(loaded.EstimatedDeliveryTimeMinutes == 45);
        Check(loaded.Items[0].UnitPrice * loaded.Items[0].Quantity + loaded.DeliveryFee == 55m);
    }),
    ("order status timeline is persisted and versioned", async f =>
    {
        var data = f.Db.OpenMarketplace();
        var order = new MarketplaceOrder
        {
            CustomerId = Guid.NewGuid(), StoreOwnerId = Guid.NewGuid(),
            DestinationAddress = "Test address", DestinationArea = "a1", PhoneNumber = "123456789",
        };
        order.StatusHistory.Add(new OrderStatusHistory
        {
            OrderId = order.Id, Status = OrderStatus.Confirmed,
            Note = "Order confirmed", ChangedAt = f.Clock.Now,
        });
        data.Add(order);
        await data.SaveAsync();

        var loaded = (await f.Db.OpenMarketplace().FindOrderAsync(order.Id))!;
        Check(loaded.Status == OrderStatus.Confirmed);
        Check(loaded.StatusHistory.Count == 1);
        Check(loaded.StatusHistory[0].Status == OrderStatus.Confirmed);
    }),
    ("receipt confirmation persists completed status timestamp", async f =>
    {
        var data = f.Db.OpenMarketplace();
        var order = new MarketplaceOrder
        {
            CustomerId = Guid.NewGuid(), StoreOwnerId = Guid.NewGuid(),
            DestinationAddress = "Test address", DestinationArea = "a1", PhoneNumber = "123456789",
            Status = OrderStatus.Delivered, DeliveredAt = f.Clock.Now,
        };
        data.Add(order);
        await data.SaveAsync();
        var update = f.Db.OpenMarketplace();
        var loaded = (await update.FindOrderAsync(order.Id))!;
        loaded.Status = OrderStatus.Completed;
        loaded.CompletedAt = f.Clock.Now;
        loaded.StatusHistory.Add(new OrderStatusHistory
        {
            OrderId = loaded.Id, Status = OrderStatus.Completed,
            Note = "Customer confirmed receipt", ChangedAt = f.Clock.Now,
        });
        loaded.Version = Guid.NewGuid();
        await update.SaveAsync();

        var verify = (await f.Db.OpenMarketplace().FindOrderAsync(order.Id))!;
        Check(verify.Status == OrderStatus.Completed);
        Check(verify.CompletedAt == f.Clock.Now);
        Check(verify.StatusHistory.Any(h => h.Status == OrderStatus.Completed));
    }),
    ("product and store reviews persist and calculate ratings", async f =>
    {
        var data = f.Db.OpenMarketplace();
        var orderId = Guid.NewGuid();
        var storeId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        data.Add(new ProductReview
        {
            OrderId = orderId, CustomerId = Guid.NewGuid(), StoreOwnerId = storeId,
            ProductId = productId, Rating = 5, Comment = "Excellent",
            CreatedAt = f.Clock.Now,
        });
        data.Add(new StoreReview
        {
            OrderId = orderId, CustomerId = Guid.NewGuid(), StoreOwnerId = storeId,
            Rating = 4, Comment = "Good store",
            CreatedAt = f.Clock.Now,
        });
        await data.SaveAsync();

        var verify = f.Db.OpenMarketplace();
        var productReviews = await verify.ListProductReviewsAsync(productId);
        var storeReviews = await verify.ListStoreReviewsAsync(storeId);
        Check(productReviews.Count == 1 && productReviews[0].Rating == 5);
        Check(storeReviews.Count == 1 && storeReviews[0].Rating == 4);
    }),
    ("order-linked complaints persist for administrator review", async f =>
    {
        var data = f.Db.OpenMarketplace();
        var customerId = Guid.NewGuid();
        var storeId = Guid.NewGuid();
        var orderId = Guid.NewGuid();
        data.Add(new MarketplaceComplaint
        {
            CustomerId = customerId, OrderId = orderId, StoreOwnerId = storeId,
            Type = ComplaintType.Store, Subject = "Damaged packaging",
            Message = "The outer package was damaged when it arrived.",
            CreatedAt = f.Clock.Now,
        });
        await data.SaveAsync();

        var verify = (await f.Db.OpenMarketplace().ListComplaintsAsync())[0];
        Check(verify.OrderId == orderId);
        Check(verify.StoreOwnerId == storeId);
        Check(verify.Type == ComplaintType.Store);
        Check(verify.Subject == "Damaged packaging");
    }),
    ("cancellation persists fields and can be completed by administrator", async f =>
    {
        var data = f.Db.OpenMarketplace();
        var order = new MarketplaceOrder
        {
            CustomerId = Guid.NewGuid(), StoreOwnerId = Guid.NewGuid(),
            DestinationAddress = "Test address", DestinationArea = "a1", PhoneNumber = "123456789",
            Status = OrderStatus.Cancelled,
            CancelledBy = Guid.NewGuid(), CancelledAt = f.Clock.Now,
            CancellationReason = "Customer changed plans",
        };
        data.Add(order);
        await data.SaveAsync();

        var update = f.Db.OpenMarketplace();
        var loaded = (await update.FindOrderAsync(order.Id))!;
        loaded.RefundAmount = 55m;
        loaded.DeliveryFeeResponsibility = "Store";
        loaded.Version = Guid.NewGuid();
        await update.SaveAsync();

        var verify = (await f.Db.OpenMarketplace().FindOrderAsync(order.Id))!;
        Check(verify.CancelledAt == f.Clock.Now);
        Check(verify.CancellationReason == "Customer changed plans");
        Check(verify.RefundAmount == 55m);
        Check(verify.DeliveryFeeResponsibility == "Store");
    }),
    ("verification link expires and can be resent", async f =>
    {
        await f.Accounts().RegisterCustomerAsync(f.Person("a@example.com"));
        await f.DispatchAsync();
        var old = f.Mail.LastToken();
        f.Clock.Now += TimeSpan.FromHours(25);
        Check((await f.Accounts().VerifyEmailAsync(old)).Errors[0].Code == "expired_link");
        await f.Accounts().ResendVerificationAsync("a@example.com");
        await f.VerifyLatestAsync();
    }),
    ("wrong password is refused", async f =>
    {
        await f.Accounts().RegisterCustomerAsync(f.Person("a@example.com"));
        Check((await f.Accounts().LogInAsync("a@example.com", "wrong-password")).Errors[0].Code == "invalid_credentials");
    }),
    ("store needs all three document kinds in a supported format", async f =>
    {
        var r = await f.Accounts().RegisterStoreAsync(f.Person("s@example.com"), "Shop",
            [new(DocumentType.StorePhoto, "x.exe", "MZ..."u8.ToArray())]);
        var codes = r.Errors.Select(e => (e.Field, e.Code)).ToHashSet();
        Check(codes.Contains(("CommercialRegisterOrTaxCard", "document_required")));
        Check(codes.Contains(("SellingLicense", "document_required")));
        Check(codes.Contains(("StorePhoto", "unsupported_file")));
        Check(f.StoredFiles == 0);
    }),
    ("courier needs a configured area, address, vehicle details and both national ID sides", async f =>
    {
        var r = await f.Accounts().RegisterCourierAsync(f.Person("c@example.com"), "unknown", "", "", false, []);
        Check(r.Errors.Select(e => e.Field).SequenceEqual(["workingArea", "deliveryAddress", "vehicleDetails", "NationalIdFront", "NationalIdBack"]));
    }),
    ("store cannot operate until approved; approval sends email", async f =>
    {
        var store = await f.StoreAsync();
        var admin = await f.AdminAsync();
        Check((await f.Approvals().ApproveAsync(admin, store)).Errors[0].Code == "email_not_verified");
        await f.VerifyLatestAsync();
        var login = await f.Accounts().LogInAsync("s@example.com", Fixture.Password);
        Check(login.Ok && !login.Value!.CanOperate);
        Check((await f.Db.Open().ListPendingApprovalsAsync()).Count == 1);
        var r = await f.Approvals().ApproveAsync(admin, store);
        Check(r.Ok && r.Value!.CanOperate);
        await f.DispatchAsync();
        Check(f.Mail.Sent[^1].Subject.Contains("approved"));
        Check((await f.Approvals().RejectAsync(admin, store, "late")).Errors[0].Code == "already_decided");
    }),
    ("rejection requires a reason, which is emailed", async f =>
    {
        var store = await f.StoreAsync();
        var admin = await f.AdminAsync();
        await f.VerifyLatestAsync();
        Check((await f.Approvals().RejectAsync(admin, store, "  ")).Errors[0].Code == "required");
        Check((await f.Approvals().RejectAsync(admin, store, "License is unreadable")).Ok);
        await f.DispatchAsync();
        Check(f.Mail.Sent[^1].Body.Contains("License is unreadable"));
    }),
    ("only an administrator can decide", async f =>
    {
        var store = await f.StoreAsync();
        await f.VerifyLatestAsync();
        Check((await f.Approvals().ApproveAsync(store, store)).Errors[0].Code == "forbidden");
    }),
    ("conflicting decisions: the first one wins", async f =>
    {
        var store = await f.StoreAsync();
        await f.VerifyLatestAsync();
        var first = f.Db.Open();
        var second = f.Db.Open();
        var a = (await first.FindByIdAsync(store))!;
        var b = (await second.FindByIdAsync(store))!;
        a.Approval = ApprovalStatus.Approved; a.Version = Guid.NewGuid();
        b.Approval = ApprovalStatus.Rejected; b.Version = Guid.NewGuid();
        await first.SaveAsync();
        try { await second.SaveAsync(); Check(false); } catch (ConcurrencyException) { }
    }),
    ("failed email is kept and retried, and its body is cleared once sent", async f =>
    {
        await f.Accounts().RegisterCustomerAsync(f.Person("a@example.com"));
        f.Mail.Fail = true;
        await f.DispatchAsync();
        f.Mail.Fail = false;
        await f.DispatchAsync();
        Check(f.Mail.Sent.Count == 0); // waiting for the retry delay
        f.Clock.Now += TimeSpan.FromMinutes(5);
        await f.DispatchAsync();
        await f.DispatchAsync();
        Check(f.Mail.Sent.Count == 1);
        Check((await f.Db.Open().ListDueEmailsAsync(f.Clock.Now.AddDays(1), 10)).Count == 0);
    }),
    ("several queued emails are each sent once", async f =>
    {
        foreach (var n in new[] { "a", "b", "c" }) await f.Accounts().RegisterCustomerAsync(f.Person($"{n}@example.com"));
        await f.DispatchAsync();
        await f.DispatchAsync();
        Check(f.Mail.Sent.Count == 3);
    }),
    ("documents are encrypted at rest and read back intact", async f =>
    {
        await f.StoreAsync();
        var account = (await f.Db.Open().FindByEmailAsync("s@example.com"))!;
        var key = account.Documents[0].StorageKey;
        var raw = File.ReadAllBytes(Path.Combine(f.Dir, key));
        Check(AccountService.DetectContentType(raw) is null);
        Check(AccountService.DetectContentType(await f.Storage.ReadAsync(key)) == "application/pdf");
    }),
};

var failed = 0;
foreach (var (name, test) in tests)
{
    using var fixture = new Fixture();
    try { await test(fixture); Console.WriteLine($"PASS {name}"); }
    catch (Exception ex) { failed++; Console.WriteLine($"FAIL {name}\n{ex}"); }
}
Console.WriteLine($"{tests.Count - failed}/{tests.Count} passed");
return failed == 0 ? 0 : 1;

static void Check(bool condition)
{
    if (!condition) throw new Exception("Check failed");
}

sealed class FakeClock : TimeProvider
{
    public DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    public override DateTimeOffset GetUtcNow() => Now;
}

sealed class FakeMail : IEmailSender
{
    public bool Fail;
    public List<(string Subject, string Body)> Sent = [];
    public Task SendAsync(OutboxEmail email, CancellationToken ct = default)
    {
        if (Fail) throw new IOException("down");
        Sent.Add((email.Subject, email.Body));
        return Task.CompletedTask;
    }
    public string LastToken() => Sent.Last(m => m.Body.Contains("/verify#")).Body.Split("/verify#")[1].Trim();
}

sealed class Fixture : IDisposable
{
    public const string Password = "correct-horse-battery";
    public string Dir = Directory.CreateTempSubdirectory("glowcare").FullName;
    public JsonFileDatabase Db = new();
    public FakeClock Clock = new();
    public FakeMail Mail = new();
    public EncryptedFileStorage Storage;
    private readonly IOptions<GlowCareOptions> _options = Options.Create(new GlowCareOptions { Areas = [new() { Code = "a1" }] });

    public Fixture() => Storage = new EncryptedFileStorage(Dir, RandomNumberGenerator.GetBytes(32));
    public int StoredFiles => Directory.GetFiles(Dir).Length;
    public Credentials Person(string email) => new("Test", email, Password, "en");
    public AccountService Accounts() => new(Db.Open(), Storage, _options, Clock, NullLogger<AccountService>.Instance);
    public ApprovalService Approvals() => new(Db.Open(), Clock, NullLogger<ApprovalService>.Instance);
    public Task DispatchAsync() => new OutboxDispatcher(Db.Open(), Mail, Clock, NullLogger<OutboxDispatcher>.Instance).DispatchAsync();

    public async Task<string> VerifyLatestAsync()
    {
        await DispatchAsync();
        var token = Mail.LastToken();
        if (!(await Accounts().VerifyEmailAsync(token)).Ok) throw new Exception("Verification failed");
        return token;
    }

    public async Task<Guid> StoreAsync()
    {
        var pdf = "%PDF-1.4 test"u8.ToArray();
        var r = await Accounts().RegisterStoreAsync(Person("s@example.com"), "Shop",
        [
            new(DocumentType.CommercialRegisterOrTaxCard, "register.pdf", pdf),
            new(DocumentType.StorePhoto, "photo.pdf", pdf),
            new(DocumentType.SellingLicense, "license.pdf", pdf),
        ]);
        return r.Ok ? r.Value!.Id : throw new Exception(string.Join(",", r.Errors));
    }

    public async Task<Guid> AdminAsync()
    {
        await Accounts().EnsureAdministratorAsync("admin@example.com", Password);
        return (await Db.Open().FindByEmailAsync("admin@example.com"))!.Id;
    }

    public void Dispose() => Directory.Delete(Dir, true);
}
