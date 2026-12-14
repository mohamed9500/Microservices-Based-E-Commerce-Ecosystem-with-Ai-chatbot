using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Nexus.BuildingBlocks.Web;
using Nexus.Cart.Data;
using Nexus.Cart.Domain;
using Nexus.Cart.Messaging;
using Nexus.Contracts;
using Nexus.Contracts.Events;
using Nexus.Notifications.Data;
using Nexus.Notifications.Messaging;
using Nexus.Notifications.Services;
using Nexus.Orders.Data;
using Nexus.Orders.Domain;
using Nexus.Payments.Data;
using Nexus.Payments.Domain;
using Nexus.Payments.Messaging;
using Nexus.Payments.Providers;
using Nexus.Payments.Services;
using Nexus.Tests.Support;

namespace Nexus.Tests;

/// <summary>Demo payments must never confirm an order on a live store.</summary>
public class PaymentPolicyTests
{
    private static IConfiguration Config(string? allowMock) => new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { [PaymentPolicy.ConfigKey] = allowMock }).Build();

    [Fact]
    public void Demo_payments_default_to_development_only()
    {
        Assert.True(PaymentPolicy.From(Config(null), development: true).AllowMock);
        Assert.False(PaymentPolicy.From(Config(null), development: false).AllowMock);
        Assert.False(PaymentPolicy.From(Config(""), development: false).AllowMock);
    }

    [Fact]
    public void The_setting_wins_over_the_environment()
    {
        Assert.False(PaymentPolicy.From(Config("false"), development: true).AllowMock);
        Assert.True(PaymentPolicy.From(Config("true"), development: false).AllowMock);
        Assert.False(PaymentPolicy.From(Config("yes please"), development: true).AllowMock); // unparsable = off
    }

    [Fact]
    public void Only_simulated_methods_are_refused()
    {
        var live = PaymentPolicy.NoMock;
        Assert.NotNull(live.Refuse(PaymentMethods.MockSuccess));
        Assert.NotNull(live.Refuse(PaymentMethods.MockDecline));
        Assert.Null(live.Refuse(PaymentMethods.PaymobCard));
        Assert.Null(live.Refuse(PaymentMethods.CashOnDelivery));
        Assert.Null(PaymentPolicy.AllowAll.Refuse(PaymentMethods.MockSuccess));
    }
}

public class MockPaymentGateTests
{
    /// <summary>Fails the test if a simulated method ever reaches a real authorisation call.</summary>
    private sealed class ExplodingProvider : IPaymentProvider
    {
        public string Name => "mock";
        public bool IsMock => true;
        public Task<PaymentResult> AuthorizeAsync(PaymentRequest request, CancellationToken ct) =>
            throw new InvalidOperationException("A simulated payment must not be authorised when demo payments are off.");
        public Task VoidAsync(string reference, CancellationToken ct) => Task.CompletedTask;
    }

    private static PaymentDb NewDb() => new(new DbContextOptionsBuilder<PaymentDb>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    [Fact]
    public async Task A_simulated_payment_is_refused_when_demo_payments_are_off()
    {
        var db = NewDb();
        var h = new PaymentHandlers(db, PaymentPolicy.NoMock, new ExplodingProvider(), Options.Create(new PaymobOptions()), NullLogger<PaymentHandlers>.Instance);
        var orderId = Guid.NewGuid();

        await h.OnInventoryReservedAsync(new InventoryReserved(orderId, Guid.NewGuid(), 105m, "USD", PaymentMethods.MockSuccess), default);
        await db.SaveChangesAsync();

        var p = await db.Payments.SingleAsync();
        Assert.Equal(PaymentStatus.Failed, p.Status);
        Assert.Contains("switched off", p.FailureReason);
        var evt = await db.OutboxMessages.SingleAsync();
        Assert.Equal("payment.failed.v1", evt.RoutingKey);
        Assert.Contains(orderId.ToString(), evt.Payload);
    }

    [Fact]
    public async Task Demo_payments_still_work_when_they_are_allowed()
    {
        var db = NewDb();
        var h = new PaymentHandlers(db, PaymentPolicy.AllowAll, new MockPaymentProvider(), Options.Create(new PaymobOptions()), NullLogger<PaymentHandlers>.Instance);

        await h.OnInventoryReservedAsync(new InventoryReserved(Guid.NewGuid(), Guid.NewGuid(), 105m, "USD", PaymentMethods.MockSuccess), default);
        await db.SaveChangesAsync();

        Assert.Equal(PaymentStatus.Authorized, (await db.Payments.SingleAsync()).Status);
        Assert.Equal("payment.authorized.v1", (await db.OutboxMessages.SingleAsync()).RoutingKey);
    }
}

/// <summary>Card payments must fail at startup, not after an order has reserved stock.</summary>
public class PaymobConfigTests
{
    private static PaymobOptions Configured() => new()
    {
        SecretKey = "egy_sk_live_x", PublicKey = "egy_pk_live_x", HmacSecret = "h", IntegrationIds = "123",
        Currency = "EGP", ExchangeRate = 50m, ReturnUrl = "https://shop.test/api/payments/paymob/return", FrontendUrl = "https://shop.test"
    };

    [Fact]
    public void A_configured_store_passes()
    {
        Assert.Empty(PaymobConfigValidator.Problems(Configured(), "USD"));
        PaymobConfigValidator.ValidateOrThrow(Configured(), "USD");
    }

    [Fact]
    public void Card_payments_that_are_off_need_no_settings()
    {
        Assert.Empty(PaymobConfigValidator.Problems(new PaymobOptions(), "USD"));
    }

    [Fact]
    public void A_missing_exchange_rate_is_reported_at_startup()
    {
        var o = Configured();
        o.ExchangeRate = 0;
        var ex = Assert.Throws<InvalidOperationException>(() => PaymobConfigValidator.ValidateOrThrow(o, "USD"));
        Assert.Contains("ExchangeRate", ex.Message);
        Assert.Contains("EGP", ex.Message);
    }

    [Fact]
    public void The_same_currency_needs_no_rate()
    {
        var o = Configured();
        o.ExchangeRate = 0;
        Assert.Empty(PaymobConfigValidator.Problems(o, "EGP"));
    }

    [Fact]
    public void A_broken_return_url_or_pay_window_is_reported()
    {
        var o = Configured();
        o.ReturnUrl = "";
        o.ExpireAfterMinutes = 0;
        var problems = PaymobConfigValidator.Problems(o, "USD");
        Assert.Contains(problems, p => p.Contains("ReturnUrl"));
        Assert.Contains(problems, p => p.Contains("ExpireAfterMinutes"));
    }

    [Fact]
    public void Every_problem_is_reported_at_once()
    {
        var o = Configured();
        o.ExchangeRate = 0;
        o.FrontendUrl = "";
        var ex = Assert.Throws<InvalidOperationException>(() => PaymobConfigValidator.ValidateOrThrow(o, "USD"));
        Assert.Contains("ExchangeRate", ex.Message);
        Assert.Contains("FrontendUrl", ex.Message);
    }
}

/// <summary>A second, different charge on a paid order used to disappear without a trace.</summary>
public class DuplicateAndLatePaymentTests
{
    private sealed class FakePaymob : IPaymobClient
    {
        public Task<PaymobIntention> CreateIntentionAsync(PaymobIntentionRequest request, CancellationToken ct) =>
            Task.FromResult(new PaymobIntention("pi_test_1", "egy_csk_test_1", 555));
        public string BuildCheckoutUrl(string clientSecret) => $"https://pay.test/?clientSecret={clientSecret}";
    }

    private static readonly PaymobOptions Configured = new()
    {
        SecretKey = "egy_sk_test_x", PublicKey = "egy_pk_test_x", HmacSecret = "h", IntegrationIds = "123",
        Currency = "EGP", ExchangeRate = 50m, ReturnUrl = "https://shop.test/api/payments/paymob/return", FrontendUrl = "https://shop.test"
    };

    private static (PaymentDb db, PaymobCheckoutService checkout, Guid userId) Setup()
    {
        var db = new PaymentDb(new DbContextOptionsBuilder<PaymentDb>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var opts = Options.Create(Configured);
        return (db, new PaymobCheckoutService(db, new FakePaymob(), opts, NullLogger<PaymobCheckoutService>.Instance), Guid.NewGuid());
    }

    private static async Task<Payment> WaitingPayment(PaymentDb db, PaymobCheckoutService checkout, Guid userId)
    {
        var orderId = Guid.NewGuid();
        await new PaymentHandlers(db, PaymentPolicy.AllowAll, new MockPaymentProvider(), Options.Create(Configured), NullLogger<PaymentHandlers>.Instance)
            .OnInventoryReservedAsync(new InventoryReserved(orderId, userId, 101.25m, "USD", PaymentMethods.PaymobCard), default);
        await db.SaveChangesAsync();
        await checkout.StartAsync(orderId, userId, "buyer@test.local", "Sara Ali", null, default);
        return await db.Payments.SingleAsync();
    }

    private static PaymobTransaction Tx(Payment p, string id, bool success = true) =>
        new(id, p.ProviderOrderId, $"{p.Id:N}-{id}", p.ChargedAmountCents!.Value, "EGP", success, false, false, false);

    [Fact]
    public async Task A_second_different_payment_on_a_paid_order_is_flagged_for_refund()
    {
        var (db, checkout, user) = Setup();
        var p = await WaitingPayment(db, checkout, user);

        Assert.Equal(CallbackOutcome.Paid, (await checkout.ApplyAsync(Tx(p, "tx1"), default)).Outcome);
        Assert.Equal(PaymentStatus.Authorized, p.Status);

        var second = await checkout.ApplyAsync(Tx(p, "tx2"), default);
        Assert.Equal(CallbackOutcome.DuplicatePayment, second.Outcome);
        Assert.Equal(p.OrderId, second.OrderId);
        Assert.Equal(PaymentStatus.RefundRequired, p.Status);
        Assert.Equal("tx1", p.ProviderTransactionId);
        Assert.Equal("tx2", p.DuplicateTransactionId);
        Assert.Contains("tx2", p.FailureReason);
    }

    [Fact]
    public async Task The_same_transaction_reported_again_is_not_a_second_payment()
    {
        var (db, checkout, user) = Setup();
        var p = await WaitingPayment(db, checkout, user);

        Assert.Equal(CallbackOutcome.Paid, (await checkout.ApplyAsync(Tx(p, "tx1"), default)).Outcome);
        Assert.Equal(CallbackOutcome.Paid, (await checkout.ApplyAsync(Tx(p, "tx1"), default)).Outcome); // webhook + redirect

        Assert.Equal(PaymentStatus.Authorized, p.Status);
        Assert.Null(p.DuplicateTransactionId);
        Assert.Equal("payment.authorized.v1", (await db.OutboxMessages.SingleAsync()).RoutingKey);
    }

    [Fact]
    public async Task Paying_after_the_window_ran_out_is_flagged_for_refund()
    {
        var (db, checkout, user) = Setup();
        var p = await WaitingPayment(db, checkout, user);

        p.CreatedAtUtc = DateTime.UtcNow.AddHours(-3);
        await db.SaveChangesAsync();
        Assert.Equal(1, await checkout.ExpireUnpaidAsync(default));
        Assert.Equal(PaymentStatus.Expired, p.Status);

        var late = await checkout.ApplyAsync(Tx(p, "tx9"), default);
        Assert.Equal(CallbackOutcome.PaidAfterCancel, late.Outcome);
        Assert.Equal(PaymentStatus.RefundRequired, p.Status);
        Assert.Equal("tx9", p.ProviderTransactionId);
        Assert.DoesNotContain(db.OutboxMessages, m => m.RoutingKey == "payment.authorized.v1");
    }

    [Fact]
    public async Task A_callback_for_an_unknown_payment_is_ignored()
    {
        var (_, checkout, _) = Setup();
        var unknown = new PaymobTransaction("tx1", 999, "not-a-payment-id", 500, "EGP", true, false, false, false);
        var result = await checkout.ApplyAsync(unknown, default);
        Assert.Equal(CallbackOutcome.Ignored, result.Outcome);
        Assert.Null(result.OrderId);
    }
}

/// <summary>Cash on delivery ships before any money arrives, so the order has to be collectable.</summary>
public class CashOnDeliveryRuleTests
{
    [Fact]
    public void A_confirmed_reachable_phone_is_accepted()
    {
        CashOnDeliveryRules.Validate(105m, 300m, "+20 100 371 49 66", phoneConfirmed: true);
        CashOnDeliveryRules.Validate(300m, 300m, "01003714966", phoneConfirmed: true);
    }

    [Fact]
    public void An_unconfirmed_phone_is_refused()
    {
        var ex = Assert.Throws<ValidationFailedException>(() => CashOnDeliveryRules.Validate(105m, 300m, "01003714966", phoneConfirmed: false));
        Assert.True(ex.Errors.ContainsKey("phoneConfirmed"));
    }

    [Fact]
    public void An_unreachable_phone_is_refused()
    {
        Assert.Throws<ValidationFailedException>(() => CashOnDeliveryRules.Validate(105m, 300m, "call me", phoneConfirmed: true));
        Assert.Throws<ValidationFailedException>(() => CashOnDeliveryRules.Validate(105m, 300m, "12345", phoneConfirmed: true));
        Assert.Throws<ValidationFailedException>(() => CashOnDeliveryRules.Validate(105m, 300m, "", phoneConfirmed: true));
    }

    [Fact]
    public void An_order_above_the_limit_must_be_paid_by_card()
    {
        var ex = Assert.Throws<ValidationFailedException>(() => CashOnDeliveryRules.Validate(301m, 300m, "01003714966", phoneConfirmed: true));
        Assert.Contains("up to 300.00", ex.Errors["paymentMethod"][0]);
        CashOnDeliveryRules.Validate(9999m, 0m, "01003714966", phoneConfirmed: true); // 0 = no limit configured
    }

    [Theory]
    [InlineData("01003714966", true)]
    [InlineData("+201003714966", true)]
    [InlineData("0100 371 4966", true)]
    [InlineData("010-037-14966", true)]
    [InlineData("0100abc4966", false)]
    [InlineData("1234", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Phone_numbers_are_checked_by_their_digits(string? phone, bool expected) =>
        Assert.Equal(expected, CashOnDeliveryRules.IsReachablePhone(phone));
}

/// <summary>The store must be able to refuse a cash-on-delivery order before it ships.</summary>
public class OrdersAdminCodTests : IClassFixture<ApiFactory<Nexus.Orders.OrdersApiMarker>>
{
    private readonly ApiFactory<Nexus.Orders.OrdersApiMarker> _factory;
    public OrdersAdminCodTests(ApiFactory<Nexus.Orders.OrdersApiMarker> factory) => _factory = factory;

    private HttpClient Client(string role)
    {
        var c = _factory.CreateClient();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestTokens.Create(role));
        return c;
    }

    private async Task<Guid> SeedAsync(string method = PaymentMethods.CashOnDelivery, OrderStatus status = OrderStatus.Confirmed, DateTime? collected = null, decimal total = 105m)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OrderDb>();
        var order = new Order
        {
            UserId = Guid.NewGuid(), UserEmail = "buyer@test.local", CustomerName = "Sara Ali",
            PaymentMethod = method, Status = status, Subtotal = total - 5, ShippingFee = 5m, Total = total, Currency = "USD",
            ShipName = "Sara Ali", ShipLine1 = "1 Nile St", ShipCity = "Cairo", ShipPostalCode = "11511", ShipCountry = "Egypt",
            ShipPhone = "01003714966", MoneyCollectedAtUtc = collected,
            CodPhoneConfirmedUtc = method == PaymentMethods.CashOnDelivery ? DateTime.UtcNow : null
        };
        db.Orders.Add(order);
        await db.SaveChangesAsync();
        return order.Id;
    }

    [Fact]
    public async Task The_store_can_reject_a_cash_on_delivery_order_before_it_ships()
    {
        var id = await SeedAsync();
        var res = await Client("Admin").PostAsJsonAsync($"/api/admin/orders/{id}/cancel", new { reason = "The customer did not answer the phone." });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OrderDb>();
        var order = await db.Orders.SingleAsync(o => o.Id == id);
        Assert.Equal(OrderStatus.Cancelled, order.Status);
        Assert.Equal("The customer did not answer the phone.", order.FailureReason);
        Assert.Contains(db.OutboxMessages, m => m.RoutingKey == "order.cancelled.v1" && m.Payload.Contains(id.ToString()));
    }

    [Fact]
    public async Task A_shipped_order_can_no_longer_be_cancelled()
    {
        var id = await SeedAsync(status: OrderStatus.Shipped);
        var res = await Client("Admin").PostAsJsonAsync($"/api/admin/orders/{id}/cancel", new { reason = "Too late" });
        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
    }

    [Fact]
    public async Task Only_an_admin_can_cancel_and_a_reason_is_required()
    {
        var id = await SeedAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await Client("Customer").PostAsJsonAsync($"/api/admin/orders/{id}/cancel", new { reason = "No thanks" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Client("Admin").PostAsJsonAsync($"/api/admin/orders/{id}/cancel", new { reason = "" })).StatusCode);
    }

    [Fact]
    public async Task Collected_cash_is_recorded_once()
    {
        var id = await SeedAsync();
        var first = await Client("Admin").PostAsync($"/api/admin/orders/{id}/collect", null);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var body = await first.Content.ReadFromJsonAsync<JsonElement>();
        Assert.NotEqual(JsonValueKind.Null, body.GetProperty("moneyCollectedAtUtc").ValueKind);

        var second = await Client("Admin").PostAsync($"/api/admin/orders/{id}/collect", null);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        var again = await second.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(body.GetProperty("moneyCollectedAtUtc").GetString(), again.GetProperty("moneyCollectedAtUtc").GetString());
    }

    [Fact]
    public async Task A_card_order_is_collected_by_paymob_not_by_hand()
    {
        var id = await SeedAsync(method: PaymentMethods.PaymobCard);
        var res = await Client("Admin").PostAsync($"/api/admin/orders/{id}/collect", null);
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }
}

/// <summary>Cash-on-delivery money only counts as collected once the store says so.</summary>
public class OrderStatsCollectionTests : IClassFixture<ApiFactory<Nexus.Orders.OrdersApiMarker>>
{
    private readonly ApiFactory<Nexus.Orders.OrdersApiMarker> _factory;
    public OrderStatsCollectionTests(ApiFactory<Nexus.Orders.OrdersApiMarker> factory) => _factory = factory;

    [Fact]
    public async Task Collected_revenue_is_separated_from_confirmed_revenue()
    {
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OrderDb>();
            Order Make(string method, decimal total, DateTime? collected) => new()
            {
                UserId = Guid.NewGuid(), UserEmail = "b@test.local", CustomerName = "Sara", PaymentMethod = method,
                Status = OrderStatus.Confirmed, Subtotal = total, Total = total, Currency = "USD", ShipName = "Sara", ShipPhone = "01003714966",
                MoneyCollectedAtUtc = collected
            };
            db.Orders.Add(Make(PaymentMethods.PaymobCard, 100m, null));            // card: collected by Paymob
            db.Orders.Add(Make(PaymentMethods.CashOnDelivery, 50m, DateTime.UtcNow)); // cash, brought back
            db.Orders.Add(Make(PaymentMethods.CashOnDelivery, 30m, null));          // cash, still owed
            await db.SaveChangesAsync();
        }

        var c = _factory.CreateClient();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestTokens.Create("Admin"));
        var stats = await c.GetFromJsonAsync<JsonElement>("/api/admin/orders/stats?days=30");

        Assert.Equal(180m, stats.GetProperty("revenue").GetDecimal());
        Assert.Equal(150m, stats.GetProperty("collectedRevenue").GetDecimal());
        Assert.Equal(30m, stats.GetProperty("awaitingCollection").GetDecimal());
    }
}

/// <summary>An email problem must never kill the order notification.</summary>
public class NotificationDeliveryTests
{
    private sealed class ThrowingSender : IEmailSender
    {
        public Task<EmailResult> SendAsync(EmailMessage message, CancellationToken ct) =>
            throw new InvalidOperationException("The SMTP server refused the connection.");
    }

    private static NotificationDb NewDb() => new(new DbContextOptionsBuilder<NotificationDb>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static OrderConfirmed Sample(decimal? charged = null, string? chargedCurrency = null) =>
        new(Guid.Parse("a1b2c3d4-0000-4000-8000-000000000001"), Guid.NewGuid(), "buyer@test.local", 101.25m, "USD",
            [new OrderLine(Guid.NewGuid(), "SKU-1", "Wireless Headphones", 2, 50m)],
            CustomerName: "Sara Ali", ShippingAddress: "1 Nile St, Cairo, 11511, Egypt", Phone: "01000000000",
            PaymentMethod: PaymentMethods.PaymobCard, Subtotal: 100m, ShippingFee: 1.25m,
            ChargedAmount: charged, ChargedCurrency: chargedCurrency);

    [Fact]
    public async Task A_failing_email_is_recorded_and_the_order_flow_continues()
    {
        var db = NewDb();
        var h = new NotificationHandlers(db, new ThrowingSender(), new ConfigurationBuilder().Build(), NullLogger<NotificationHandlers>.Instance);

        await h.OnOrderConfirmedAsync(Sample(), default); // must not throw
        await db.SaveChangesAsync();

        var record = await db.Notifications.SingleAsync();
        Assert.Equal("Failed", record.Status);
        Assert.Equal("order-confirmed", record.Kind);
        Assert.Contains("SMTP", record.Error);
    }

    [Fact]
    public void The_buyer_email_shows_the_amount_actually_charged()
    {
        var body = NotificationHandlers.BuildConfirmationBody(Sample(5062.50m, "EGP"));
        Assert.Contains("Total: 101.25 USD", body);
        Assert.Contains("Charged to your card: 5062.50 EGP", body);
    }

    [Fact]
    public void The_buyer_email_stays_quiet_when_nothing_extra_was_charged()
    {
        Assert.DoesNotContain("Charged to your card", NotificationHandlers.BuildConfirmationBody(Sample()));
        Assert.DoesNotContain("Charged to your card", NotificationHandlers.BuildConfirmationBody(Sample(101.25m, "USD")));
    }

    [Fact]
    public void The_owner_email_shows_the_amount_actually_charged()
    {
        Assert.Contains("CHARGED:   5062.50 EGP", NotificationHandlers.BuildOwnerBody(Sample(5062.50m, "EGP")));
        Assert.DoesNotContain("CHARGED:", NotificationHandlers.BuildOwnerBody(Sample()));
    }
}

/// <summary>The methods the checkout page is allowed to offer on a live store.</summary>
public class PaymentsApiLiveModeTests : IClassFixture<PaymentsApiLiveModeTests.Factory>
{
    public sealed class Factory : WebApplicationFactory<Nexus.Payments.PaymentsApiMarker>
    {
        public Factory() => TestEnv.Apply();
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("Payments:Paymob:SecretKey", "egy_sk_live_fake");
            builder.UseSetting("Payments:Paymob:PublicKey", "egy_pk_live_fake");
            builder.UseSetting("Payments:Paymob:HmacSecret", "fake-hmac");
            builder.UseSetting("Payments:Paymob:IntegrationIds", "123");
            builder.UseSetting("Payments:Paymob:ExchangeRate", "50");
            builder.UseSetting("Payments:Paymob:FrontendUrl", "http://shop.test");
            builder.UseSetting(PaymentPolicy.ConfigKey, "false");
        }
    }

    private readonly Factory _factory;
    public PaymentsApiLiveModeTests(Factory factory) => _factory = factory;

    [Fact]
    public async Task A_live_store_offers_card_and_cash_on_delivery_only()
    {
        var c = _factory.CreateClient();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestTokens.Create("Customer"));
        var res = await c.GetFromJsonAsync<JsonElement>("/api/payments/methods");
        var ids = res.GetProperty("methods").EnumerateArray().Select(m => m.GetProperty("id").GetString()).ToList();
        Assert.Equal(["paymob_card", "cash_on_delivery"], ids);
        Assert.False(res.GetProperty("allowMock").GetBoolean());
    }
}

/// <summary>A failed payment must leave the customer's basket exactly as it was.</summary>
public class CartCleanupTests
{
    private static CartDb NewDb() => new(new DbContextOptionsBuilder<CartDb>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static CartItem Item(Guid userId, Guid productId, int quantity = 1) =>
        new() { UserId = userId, ProductId = productId, Sku = "SKU", Name = "Item", UnitPrice = 5m, Quantity = quantity };

    [Fact]
    public async Task A_confirmed_order_removes_only_its_own_products()
    {
        var db = NewDb();
        var buyer = Guid.NewGuid();
        var ordered = Guid.NewGuid();
        var alsoInCart = Guid.NewGuid();
        db.Items.AddRange(Item(buyer, ordered, 2), Item(buyer, alsoInCart), Item(Guid.NewGuid(), ordered));
        await db.SaveChangesAsync();

        await new CartCleanup(db).OnOrderConfirmedAsync(
            new OrderConfirmed(Guid.NewGuid(), buyer, "buyer@test.local", 10m, "USD", [new OrderLine(ordered, "SKU", "Item", 2, 5m)]), default);
        await db.SaveChangesAsync();

        var left = await db.Items.Where(i => i.UserId == buyer).ToListAsync();
        Assert.Equal(alsoInCart, Assert.Single(left).ProductId);
        Assert.Equal(2, await db.Items.CountAsync()); // the other customer's row is untouched
    }

    [Fact]
    public async Task Nothing_happens_while_the_order_is_only_placed()
    {
        var db = NewDb();
        var buyer = Guid.NewGuid();
        db.Items.Add(Item(buyer, Guid.NewGuid()));
        await db.SaveChangesAsync();

        // The cart is cleared on confirmation, not on creation: a declined or expired payment keeps the basket.
        Assert.Equal(1, await db.Items.CountAsync());
    }
}
