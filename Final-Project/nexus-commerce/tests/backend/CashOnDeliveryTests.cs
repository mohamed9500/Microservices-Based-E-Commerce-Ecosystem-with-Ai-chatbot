using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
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

public class CashOnDeliveryPaymentTests
{
    private static (PaymentDb db, PaymentHandlers handlers) Setup()
    {
        var db = new PaymentDb(new DbContextOptionsBuilder<PaymentDb>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        return (db, new PaymentHandlers(db, PaymentPolicy.AllowAll, new MockPaymentProvider(), Options.Create(new PaymobOptions()), NullLogger<PaymentHandlers>.Instance));
    }

    private static async Task<(PaymentDb db, PaymentHandlers h, Guid orderId)> ReservedCodOrder()
    {
        var (db, h) = Setup();
        var orderId = Guid.NewGuid();
        await h.OnInventoryReservedAsync(new InventoryReserved(orderId, Guid.NewGuid(), 105m, "USD", PaymentMethods.CashOnDelivery), default);
        await db.SaveChangesAsync();
        return (db, h, orderId);
    }

    [Fact]
    public void Cash_on_delivery_is_an_accepted_payment_method()
    {
        Assert.Contains(PaymentMethods.CashOnDelivery, PaymentMethods.All);
        Assert.True(PaymentMethods.IsCashOnDelivery("cash_on_delivery"));
        Assert.False(PaymentMethods.IsCashOnDelivery(PaymentMethods.PaymobCard));
        Assert.False(PaymentMethods.IsHosted(PaymentMethods.CashOnDelivery));
    }

    [Fact]
    public async Task Cash_on_delivery_confirms_the_order_without_charging_anything()
    {
        var (db, _, orderId) = await ReservedCodOrder();

        var p = await db.Payments.SingleAsync();
        Assert.Equal(PaymentStatus.CollectOnDelivery, p.Status);
        Assert.Equal("cod", p.Provider);
        Assert.False(p.IsMock);
        Assert.Null(p.ProviderReference);
        Assert.Equal(105m, p.Amount);

        // PaymentAuthorized moves the saga on, so the order is confirmed and stays reserved.
        var outbox = await db.OutboxMessages.SingleAsync();
        Assert.Equal("payment.authorized.v1", outbox.RoutingKey);
        Assert.Contains(orderId.ToString(), outbox.Payload);

        var dto = p.ToDto();
        Assert.Equal("CollectOnDelivery", dto.Status);
        Assert.False(dto.CanPay);
        Assert.Contains("Cash on delivery", dto.Notice);
    }

    [Fact]
    public async Task Cash_on_delivery_is_handled_once()
    {
        var (db, h, orderId) = await ReservedCodOrder();
        await h.OnInventoryReservedAsync(new InventoryReserved(orderId, Guid.NewGuid(), 105m, "USD", PaymentMethods.CashOnDelivery), default);
        await db.SaveChangesAsync();
        Assert.Equal(1, await db.Payments.CountAsync());
        Assert.Equal(1, await db.OutboxMessages.CountAsync());
    }

    [Fact]
    public async Task Cancelled_cash_on_delivery_order_has_nothing_to_collect_or_refund()
    {
        var (db, h, orderId) = await ReservedCodOrder();
        await h.OnOrderCancelledAsync(new OrderCancelled(orderId, Guid.NewGuid(), "x@test.local", "Cancelled by the customer."), default);
        await db.SaveChangesAsync();

        var p = await db.Payments.SingleAsync();
        Assert.Equal(PaymentStatus.Voided, p.Status);
        Assert.NotEqual(PaymentStatus.RefundRequired, p.Status);
    }
}

public class CashOnDeliveryApiTests : IClassFixture<PaymentsApiCheckoutTests.Factory>
{
    private readonly PaymentsApiCheckoutTests.Factory _factory;
    public CashOnDeliveryApiTests(PaymentsApiCheckoutTests.Factory factory) => _factory = factory;

    [Fact]
    public async Task Methods_offer_cash_on_delivery_after_the_card()
    {
        var c = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestTokens.Create("Customer"));
        var res = await c.GetFromJsonAsync<JsonElement>("/api/payments/methods");
        var ids = res.GetProperty("methods").EnumerateArray().Select(m => m.GetProperty("id").GetString()).ToList();
        Assert.Equal(["paymob_card", "cash_on_delivery", "mock_success", "mock_decline"], ids);
        var cod = res.GetProperty("methods").EnumerateArray().Single(m => m.GetProperty("id").GetString() == "cash_on_delivery");
        Assert.Equal("cod", cod.GetProperty("kind").GetString());
    }

    /// <summary>Signs a Paymob redirect for a payment that waits for the customer, the same way Paymob does.</summary>
    private async Task<(Guid orderId, string url)> SignedReturn(bool success)
    {
        var payment = new Payment
        {
            OrderId = Guid.NewGuid(), UserId = Guid.NewGuid(), Amount = 101.25m, Currency = "USD", Provider = "paymob",
            PaymentMethod = PaymentMethods.PaymobCard, Status = PaymentStatus.AwaitingCustomer,
            ProviderOrderId = Random.Shared.NextInt64(1_000_000, 9_000_000), ChargedAmountCents = 506250, ChargedCurrency = "EGP"
        };
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PaymentDb>();
            db.Payments.Add(payment);
            await db.SaveChangesAsync();
        }
        var q = new Dictionary<string, string>
        {
            ["amount_cents"] = "506250", ["created_at"] = "2026-12-13T11:33:44.592345", ["currency"] = "EGP", ["error_occured"] = "false",
            ["has_parent_transaction"] = "false", ["id"] = Random.Shared.Next(1, 1_000_000).ToString(), ["integration_id"] = "123", ["is_3d_secure"] = "true",
            ["is_auth"] = "false", ["is_capture"] = "false", ["is_refunded"] = "false", ["is_standalone_payment"] = "true",
            ["is_voided"] = "false", ["order"] = payment.ProviderOrderId.ToString()!, ["owner"] = "1", ["pending"] = "false",
            ["source_data.pan"] = "2346", ["source_data.sub_type"] = "MasterCard", ["source_data.type"] = "card",
            ["success"] = success ? "true" : "false", ["merchant_order_id"] = $"{payment.Id:N}-1"
        };
        q["hmac"] = PaymobCallbacks.Sign(PaymobCallbacks.ConcatFromQuery(k => q.TryGetValue(k, out var v) ? v : null), "fake-hmac");
        var url = "/api/payments/paymob/return?" + string.Join("&", q.Select(kv => $"{Uri.EscapeDataString(kv.Key)}={Uri.EscapeDataString(kv.Value)}"));
        return (payment.OrderId, url);
    }

    [Fact]
    public async Task Paid_card_payment_returns_to_the_payment_successful_page()
    {
        var (orderId, url) = await SignedReturn(success: true);
        var res = await _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false }).GetAsync(url);
        Assert.Equal($"http://shop.test/order-confirmation/{orderId}?payment=success", res.Headers.Location!.ToString());
    }

    [Fact]
    public async Task Declined_card_payment_returns_to_the_order_page()
    {
        var (orderId, url) = await SignedReturn(success: false);
        var res = await _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false }).GetAsync(url);
        Assert.Equal($"http://shop.test/orders/{orderId}?payment=failed", res.Headers.Location!.ToString());
    }
}

public class CashOnDeliveryEmailTests
{
    private static OrderConfirmed Cod() => new(Guid.Parse("a1b2c3d4-0000-4000-8000-000000000001"), Guid.NewGuid(), "buyer@test.local", 105m, "USD",
        [new OrderLine(Guid.NewGuid(), "SKU-1", "Wireless Headphones", 2, 50m)],
        CustomerName: "Sara Ali", ShippingAddress: "1 Nile St, Cairo, 11511, Egypt", Phone: "01000000000",
        PaymentMethod: PaymentMethods.CashOnDelivery, Subtotal: 100m, ShippingFee: 5m);

    [Fact]
    public void Owner_alert_says_to_collect_cash_on_delivery()
    {
        var body = NotificationHandlers.BuildOwnerBody(Cod());
        Assert.Contains("cash-on-delivery order", body);
        Assert.DoesNotContain("placed and paid", body);
        Assert.Contains("Cash on delivery", body);
        Assert.Contains("COLLECT:   105.00 USD in cash", body);
        Assert.Contains("TOTAL:     105.00 USD", body);
        Assert.Equal("New order #A1B2C3D4 - 105.00 USD (cash on delivery)", NotificationHandlers.BuildOwnerSubject(Cod()));
    }

    [Fact]
    public void Buyer_confirmation_reminds_them_to_pay_the_courier()
    {
        var body = NotificationHandlers.BuildConfirmationBody(Cod());
        Assert.Contains("cash on delivery", body);
        Assert.Contains("105.00 USD", body);
    }

    [Fact]
    public void Card_orders_do_not_mention_cash()
    {
        var card = Cod() with { PaymentMethod = PaymentMethods.PaymobCard };
        Assert.DoesNotContain("COLLECT", NotificationHandlers.BuildOwnerBody(card));
        Assert.DoesNotContain("cash", NotificationHandlers.BuildConfirmationBody(card), StringComparison.OrdinalIgnoreCase);
    }
}
