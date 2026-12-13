using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Nexus.Contracts;
using Nexus.Contracts.Events;
using Nexus.Notifications.Messaging;
using Nexus.Payments;
using Nexus.Payments.Data;
using Nexus.Payments.Domain;
using Nexus.Payments.Messaging;
using Nexus.Payments.Providers;
using Nexus.Payments.Services;
using Nexus.Tests.Support;

namespace Nexus.Tests;

public class PaymobHmacTests
{
    private const string Secret = "test-hmac-secret";

    private static JsonElement Obj(long amount = 500000, bool success = true) => JsonDocument.Parse($$"""
        { "id": 192036465, "pending": false, "amount_cents": {{amount}}, "success": {{(success ? "true" : "false")}}, "is_auth": false,
          "is_capture": false, "is_standalone_payment": true, "is_voided": false, "is_refunded": false, "is_3d_secure": true,
          "integration_id": 4097558, "has_parent_transaction": false, "error_occured": false, "currency": "EGP",
          "created_at": "2024-06-13T11:33:44.592345", "owner": 1678391,
          "order": { "id": 217503754, "merchant_order_id": "0123456789abcdef0123456789abcdef-20240613" },
          "source_data": { "pan": "2346", "type": "card", "sub_type": "MasterCard" } }
        """).RootElement;

    [Fact]
    public void Concatenation_follows_paymobs_field_order()
    {
        Assert.Equal("5000002024-06-13T11:33:44.592345EGPfalsefalse1920364654097558truefalsefalsefalsetruefalse2175037541678391false2346MasterCardcardtrue",
            PaymobCallbacks.ConcatFromObject(Obj()));
    }

    [Fact]
    public void Valid_signature_passes_and_tampered_amount_fails()
    {
        var hmac = PaymobCallbacks.Sign(PaymobCallbacks.ConcatFromObject(Obj()), Secret);
        Assert.True(PaymobCallbacks.Verify(PaymobCallbacks.ConcatFromObject(Obj()), hmac, Secret));
        Assert.True(PaymobCallbacks.Verify(PaymobCallbacks.ConcatFromObject(Obj()), hmac.ToUpperInvariant(), Secret));
        Assert.False(PaymobCallbacks.Verify(PaymobCallbacks.ConcatFromObject(Obj(amount: 100)), hmac, Secret));
        Assert.False(PaymobCallbacks.Verify(PaymobCallbacks.ConcatFromObject(Obj()), hmac, "other-secret"));
        Assert.False(PaymobCallbacks.Verify(PaymobCallbacks.ConcatFromObject(Obj()), null, Secret));
    }

    [Fact]
    public void Redirect_query_signs_the_same_values_as_the_webhook()
    {
        var q = new Dictionary<string, string>
        {
            ["amount_cents"] = "500000", ["created_at"] = "2024-06-13T11:33:44.592345", ["currency"] = "EGP", ["error_occured"] = "false",
            ["has_parent_transaction"] = "false", ["id"] = "192036465", ["integration_id"] = "4097558", ["is_3d_secure"] = "true",
            ["is_auth"] = "false", ["is_capture"] = "false", ["is_refunded"] = "false", ["is_standalone_payment"] = "true",
            ["is_voided"] = "false", ["order"] = "217503754", ["owner"] = "1678391", ["pending"] = "false",
            ["source_data.pan"] = "2346", ["source_data.sub_type"] = "MasterCard", ["source_data.type"] = "card", ["success"] = "true",
            ["merchant_order_id"] = "0123456789abcdef0123456789abcdef-20240613"
        };
        string? Q(string k) => q.TryGetValue(k, out var v) ? v : null;
        Assert.Equal(PaymobCallbacks.ConcatFromObject(Obj()), PaymobCallbacks.ConcatFromQuery(Q));
        var t = PaymobCallbacks.ParseQuery(Q);
        Assert.Equal(217503754, t.PaymobOrderId);
        Assert.Equal(500000, t.AmountCents);
        Assert.True(t.Success);
        Assert.False(t.Pending);
        Assert.Equal(PaymobCallbacks.ParseObject(Obj()), t);
    }

    [Fact]
    public void Usd_orders_are_converted_to_egp_cents()
    {
        var o = new PaymobOptions { Currency = "EGP", ExchangeRate = 50m };
        Assert.Equal((5_062_50L, "EGP"), o.ToChargeAmount(101.25m, "USD"));
        Assert.Equal((12_345L, "EGP"), o.ToChargeAmount(123.45m, "EGP"));
        Assert.Throws<PaymobException>(() => new PaymobOptions { Currency = "EGP" }.ToChargeAmount(10m, "USD"));
    }
}

public class PaymobCheckoutFlowTests
{
    private sealed class FakePaymob : IPaymobClient
    {
        public PaymobIntentionRequest? Last;
        public Task<PaymobIntention> CreateIntentionAsync(PaymobIntentionRequest request, CancellationToken ct)
        {
            Last = request;
            return Task.FromResult(new PaymobIntention("pi_test_1", "egy_csk_test_1", 555));
        }
        public string BuildCheckoutUrl(string clientSecret) => $"https://pay.test/?clientSecret={clientSecret}";
    }

    private static readonly PaymobOptions Configured = new()
    {
        SecretKey = "egy_sk_test_x", PublicKey = "egy_pk_test_x", HmacSecret = "h", IntegrationIds = "123", Currency = "EGP", ExchangeRate = 50m
    };

    private static PaymentDb NewDb() => new(new DbContextOptionsBuilder<PaymentDb>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static (PaymentDb db, PaymentHandlers handlers, PaymobCheckoutService checkout, FakePaymob fake) Setup(PaymobOptions? o = null)
    {
        var db = NewDb();
        var opts = Options.Create(o ?? Configured);
        var fake = new FakePaymob();
        return (db, new PaymentHandlers(db, PaymentPolicy.AllowAll, new MockPaymentProvider(), opts, NullLogger<PaymentHandlers>.Instance),
            new PaymobCheckoutService(db, fake, opts, NullLogger<PaymobCheckoutService>.Instance), fake);
    }

    private static PaymobTransaction Tx(Payment p, long? cents = null, bool success = true) =>
        new("tx1", p.ProviderOrderId, $"{p.Id:N}-1", cents ?? p.ChargedAmountCents!.Value, "EGP", success, false, false, false);

    private static async Task<(Payment p, Guid user)> ReservedCardOrder(PaymentDb db, PaymentHandlers h, decimal total = 101.25m)
    {
        var user = Guid.NewGuid();
        await h.OnInventoryReservedAsync(new InventoryReserved(Guid.NewGuid(), user, total, "USD", PaymentMethods.PaymobCard), default);
        await db.SaveChangesAsync();
        return (await db.Payments.SingleAsync(), user);
    }

    [Fact]
    public async Task Card_order_waits_for_the_customer_and_publishes_nothing()
    {
        var (db, h, _, _) = Setup();
        var (p, _) = await ReservedCardOrder(db, h);
        Assert.Equal(PaymentStatus.AwaitingCustomer, p.Status);
        Assert.Equal("paymob", p.Provider);
        Assert.False(p.IsMock);
        Assert.Empty(db.OutboxMessages);
    }

    [Fact]
    public async Task Card_order_fails_cleanly_when_paymob_is_not_configured()
    {
        var (db, h, _, _) = Setup(new PaymobOptions());
        var (p, _) = await ReservedCardOrder(db, h);
        Assert.Equal(PaymentStatus.Failed, p.Status);
        Assert.Equal("payment.failed.v1", (await db.OutboxMessages.SingleAsync()).RoutingKey);
    }

    [Fact]
    public async Task Checkout_charges_the_server_side_amount_and_a_paid_callback_authorizes_once()
    {
        var (db, h, checkout, fake) = Setup();
        var (p, user) = await ReservedCardOrder(db, h);

        var started = await checkout.StartAsync(p.OrderId, user, "buyer@test.local", "Sara Ali", new StartCheckoutRequest("Sara Ali", "01000000000", "1 St", "Cairo", "Egypt", "11511"), default);
        Assert.Equal("https://pay.test/?clientSecret=egy_csk_test_1", started.CheckoutUrl);
        Assert.Equal(506250, fake.Last!.AmountCents); // 101.25 USD x 50
        Assert.Equal("EGP", fake.Last.Currency);
        Assert.StartsWith(p.Id.ToString("N"), fake.Last.SpecialReference);
        Assert.Equal("Sara", fake.Last.Billing.FirstName);
        Assert.Equal(555, p.ProviderOrderId);

        // Wrong amount: ignored.
        Assert.Equal(CallbackOutcome.Ignored, (await checkout.ApplyAsync(Tx(p, cents: 100), default)).Outcome);
        Assert.Equal(PaymentStatus.AwaitingCustomer, p.Status);

        var first = await checkout.ApplyAsync(Tx(p), default);
        var again = await checkout.ApplyAsync(Tx(p), default); // webhook + redirect both arrive
        Assert.Equal(CallbackOutcome.Paid, first.Outcome);
        Assert.Equal(CallbackOutcome.Paid, again.Outcome);
        Assert.Equal(p.OrderId, first.OrderId);
        Assert.Equal(PaymentStatus.Authorized, p.Status);
        Assert.Equal("payment.authorized.v1", (await db.OutboxMessages.SingleAsync()).RoutingKey);
    }

    [Fact]
    public async Task Only_the_owner_can_start_a_checkout_and_not_twice_after_paying()
    {
        var (db, h, checkout, _) = Setup();
        var (p, user) = await ReservedCardOrder(db, h);
        await Assert.ThrowsAsync<Nexus.BuildingBlocks.Web.NotFoundException>(() =>
            checkout.StartAsync(p.OrderId, Guid.NewGuid(), "x@test.local", "X", null, default));
        await checkout.StartAsync(p.OrderId, user, "b@test.local", "B", null, default);
        await checkout.ApplyAsync(Tx(p), default);
        await Assert.ThrowsAsync<Nexus.BuildingBlocks.Web.ConflictException>(() =>
            checkout.StartAsync(p.OrderId, user, "b@test.local", "B", null, default));
    }

    [Fact]
    public async Task Declined_card_keeps_the_order_payable()
    {
        var (db, h, checkout, _) = Setup();
        var (p, user) = await ReservedCardOrder(db, h);
        await checkout.StartAsync(p.OrderId, user, "b@test.local", "B", null, default);
        Assert.Equal(CallbackOutcome.Declined, (await checkout.ApplyAsync(Tx(p, success: false), default)).Outcome);
        Assert.Equal(PaymentStatus.AwaitingCustomer, p.Status);
        Assert.NotNull(p.FailureReason);
        Assert.Empty(db.OutboxMessages);
    }

    [Fact]
    public async Task Cancelled_unpaid_order_is_voided_and_a_late_payment_is_flagged_for_refund()
    {
        var (db, h, checkout, _) = Setup();
        var (p, user) = await ReservedCardOrder(db, h);
        await checkout.StartAsync(p.OrderId, user, "b@test.local", "B", null, default);
        await h.OnOrderCancelledAsync(new OrderCancelled(p.OrderId, user, "b@test.local", "Cancelled by customer"), default);
        await db.SaveChangesAsync();
        Assert.Equal(PaymentStatus.Voided, p.Status);

        Assert.Equal(CallbackOutcome.PaidAfterCancel, (await checkout.ApplyAsync(Tx(p), default)).Outcome);
        Assert.Equal(PaymentStatus.RefundRequired, p.Status);
        Assert.Empty(db.OutboxMessages); // the order is not confirmed again
    }

    [Fact]
    public async Task Unpaid_card_orders_expire_and_release_the_order()
    {
        var (db, h, checkout, _) = Setup();
        var (p, _) = await ReservedCardOrder(db, h);
        p.CreatedAtUtc = DateTime.UtcNow.AddHours(-2);
        await db.SaveChangesAsync();
        Assert.Equal(1, await checkout.ExpireUnpaidAsync(default));
        Assert.Equal(PaymentStatus.Expired, p.Status);
        Assert.Contains("Not paid within", p.FailureReason);
        Assert.Equal("payment.failed.v1", (await db.OutboxMessages.SingleAsync()).RoutingKey);
    }
}

public class PaymentsApiCheckoutTests : IClassFixture<PaymentsApiCheckoutTests.Factory>
{
    public sealed class Factory : WebApplicationFactory<PaymentsApiMarker>
    {
        public Factory() => TestEnv.Apply();
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("Payments:Paymob:SecretKey", "egy_sk_test_fake");
            builder.UseSetting("Payments:Paymob:PublicKey", "egy_pk_test_fake");
            builder.UseSetting("Payments:Paymob:HmacSecret", "fake-hmac");
            builder.UseSetting("Payments:Paymob:IntegrationIds", "123");
            builder.UseSetting("Payments:Paymob:ExchangeRate", "50"); // the store prices in USD, Paymob charges EGP
            builder.UseSetting("Payments:Paymob:FrontendUrl", "http://shop.test");
        }
    }

    private readonly Factory _factory;
    public PaymentsApiCheckoutTests(Factory factory) => _factory = factory;

    private HttpClient Client(bool auth = true)
    {
        var c = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        if (auth) c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestTokens.Create("Customer"));
        return c;
    }

    [Fact]
    public async Task Methods_list_card_payment_in_test_mode()
    {
        var res = await Client().GetFromJsonAsync<JsonElement>("/api/payments/methods");
        Assert.True(res.GetProperty("paymob").GetProperty("enabled").GetBoolean());
        Assert.True(res.GetProperty("paymob").GetProperty("testMode").GetBoolean());
        Assert.Equal("paymob_card", res.GetProperty("methods")[0].GetProperty("id").GetString());
    }

    [Fact]
    public async Task Methods_require_sign_in()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Client(auth: false).GetAsync("/api/payments/methods")).StatusCode);
    }

    [Fact]
    public async Task Webhook_with_a_bad_signature_is_rejected_without_sign_in()
    {
        var body = new { type = "TRANSACTION", obj = new { id = 1, amount_cents = 100, success = true, order = new { id = 5 } } };
        var res = await Client(auth: false).PostAsJsonAsync("/api/payments/paymob/webhook?hmac=deadbeef", body);
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }

    [Fact]
    public async Task Return_with_a_bad_signature_redirects_to_the_storefront()
    {
        var res = await Client(auth: false).GetAsync("/api/payments/paymob/return?id=1&success=true&order=5&hmac=deadbeef");
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.Equal("http://shop.test/orders?payment=invalid", res.Headers.Location!.ToString());
    }

    [Fact]
    public async Task Checkout_for_an_unknown_order_is_404()
    {
        var res = await Client().PostAsJsonAsync($"/api/payments/order/{Guid.NewGuid()}/checkout", new { });
        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
    }
}

public class OwnerOrderEmailTests
{
    private static OrderConfirmed Sample() => new(Guid.Parse("a1b2c3d4-0000-4000-8000-000000000001"), Guid.NewGuid(), "buyer@test.local", 105m, "USD",
        [new OrderLine(Guid.NewGuid(), "SKU-1", "Wireless Headphones", 2, 50m)],
        CustomerName: "Sara Ali", ShippingAddress: "1 Nile St, Cairo, 11511, Egypt", Phone: "01000000000",
        PaymentMethod: PaymentMethods.PaymobCard, Subtotal: 100m, ShippingFee: 5m);

    [Fact]
    public void Owner_email_has_buyer_items_and_total()
    {
        var body = NotificationHandlers.BuildOwnerBody(Sample());
        Assert.Contains("Sara Ali <buyer@test.local>", body);
        Assert.Contains("2 x Wireless Headphones (SKU-1) @ 50.00 USD = 100.00 USD", body);
        Assert.Contains("TOTAL:     105.00 USD", body);
        Assert.Contains("Card (Paymob)", body);
        Assert.Contains("1 Nile St, Cairo", body);
        Assert.Equal("New order #A1B2C3D4 - 105.00 USD", NotificationHandlers.BuildOwnerSubject(Sample()));
    }

    [Fact]
    public void Owner_email_copes_with_old_events_without_the_new_fields()
    {
        var old = new OrderConfirmed(Guid.NewGuid(), Guid.NewGuid(), "b@test.local", 10m, "USD", [new OrderLine(Guid.NewGuid(), "S", "N", 1, 10m)]);
        var body = NotificationHandlers.BuildOwnerBody(old);
        Assert.Contains("TOTAL:     10.00 USD", body);
        Assert.DoesNotContain("Subtotal", body);
    }

    [Fact]
    public void Recipients_come_from_configuration()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Email:OrderAlertTo"] = "owner@test.local; team@test.local, not-an-email" }).Build();
        var h = new NotificationHandlers(null!, null!, config, NullLogger<NotificationHandlers>.Instance);
        Assert.Equal(["owner@test.local", "team@test.local"], h.OwnerRecipients());
        var none = new NotificationHandlers(null!, null!, new ConfigurationBuilder().Build(), NullLogger<NotificationHandlers>.Instance);
        Assert.Empty(none.OwnerRecipients());
    }
}
