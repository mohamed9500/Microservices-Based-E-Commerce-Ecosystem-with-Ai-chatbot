using System.Globalization;
using System.Text;
using Nexus.BuildingBlocks.Messaging;
using Nexus.Contracts;
using Nexus.Contracts.Events;
using Nexus.Notifications.Data;
using Nexus.Notifications.Domain;
using Nexus.Notifications.Services;

namespace Nexus.Notifications.Messaging;

public sealed class NotificationHandlers(NotificationDb db, IEmailSender sender, IConfiguration config, ILogger<NotificationHandlers> logger)
{
    /// <summary>Notification rows for the store owner use this user id, so they never show up in a customer's list.</summary>
    public static readonly Guid StoreOwnerUserId = Guid.Empty;

    private static string Money(decimal v, string currency) => $"{v.ToString("0.00", CultureInfo.InvariantCulture)} {currency}";
    /// <summary>The amount the card was actually charged, when the provider charged a different currency.</summary>
    private static string? ChargedLine(OrderConfirmed e) =>
        e.ChargedAmount is { } charged && !string.IsNullOrWhiteSpace(e.ChargedCurrency)
            ? Money(charged, e.ChargedCurrency)
            : null;
    private static string ShortRef(Guid id) => id.ToString("N")[..8].ToUpperInvariant();

    public static string BuildConfirmationBody(OrderConfirmed e)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Thank you for your order!").AppendLine();
        sb.AppendLine($"Order reference: {e.OrderId}");
        foreach (var i in e.Items) sb.AppendLine($" - {i.Quantity} x {i.Name} @ {i.UnitPrice:0.00} {e.Currency}");
        sb.AppendLine().AppendLine($"Total: {e.Total:0.00} {e.Currency}");
        if (ChargedLine(e) is { } chargedTotal && !string.Equals(e.ChargedCurrency, e.Currency, StringComparison.OrdinalIgnoreCase))
            sb.AppendLine($"Charged to your card: {chargedTotal}");
        if (IsCashOnDelivery(e))
            sb.AppendLine().AppendLine($"Payment: cash on delivery. Please have {Money(e.Total, e.Currency)} ready for the courier when your order arrives.");
        return sb.ToString();
    }

    public static string PaymentLabel(string? method) => method switch
    {
        "paymob_card" => "Card (Paymob)",
        PaymentMethods.CashOnDelivery => "Cash on delivery (collect on delivery)",
        "mock_success" or "mock_decline" => "Mock payment (development, no real money)",
        null or "" => "-",
        _ => method
    };

    private static bool IsCashOnDelivery(OrderConfirmed e) => PaymentMethods.IsCashOnDelivery(e.PaymentMethod);

    public static string BuildOwnerSubject(OrderConfirmed e) =>
        $"New order #{ShortRef(e.OrderId)} - {Money(e.Total, e.Currency)}{(IsCashOnDelivery(e) ? " (cash on delivery)" : "")}";

    /// <summary>The store owner's alert: who ordered, what, where to ship, and how much was paid.</summary>
    public static string BuildOwnerBody(OrderConfirmed e)
    {
        var sb = new StringBuilder();
        sb.AppendLine(IsCashOnDelivery(e)
            ? "A customer just placed a cash-on-delivery order on Nexus Commerce. Nothing was paid online yet."
            : "A customer just placed and paid for an order on Nexus Commerce.").AppendLine();
        sb.AppendLine($"Order:     #{ShortRef(e.OrderId)} ({e.OrderId})");
        sb.AppendLine($"Customer:  {(string.IsNullOrWhiteSpace(e.CustomerName) ? "-" : e.CustomerName)} <{e.UserEmail}>");
        if (!string.IsNullOrWhiteSpace(e.Phone)) sb.AppendLine($"Phone:     {e.Phone}");
        if (!string.IsNullOrWhiteSpace(e.ShippingAddress)) sb.AppendLine($"Ship to:   {e.ShippingAddress}");
        sb.AppendLine($"Payment:   {PaymentLabel(e.PaymentMethod)}");
        sb.AppendLine($"Time:      {DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)} UTC").AppendLine();
        sb.AppendLine("Items:");
        foreach (var i in e.Items)
            sb.AppendLine($" - {i.Quantity} x {i.Name} ({i.Sku}) @ {Money(i.UnitPrice, e.Currency)} = {Money(i.UnitPrice * i.Quantity, e.Currency)}");
        sb.AppendLine();
        if (e.Subtotal is { } sub) sb.AppendLine($"Subtotal:  {Money(sub, e.Currency)}");
        if (e.ShippingFee is { } fee) sb.AppendLine($"Shipping:  {(fee == 0 ? "Free" : Money(fee, e.Currency))}");
        sb.AppendLine($"TOTAL:     {Money(e.Total, e.Currency)}");
        if (ChargedLine(e) is { } charged) sb.AppendLine($"CHARGED:   {charged} on the card (the receipt the customer sees)");
        if (IsCashOnDelivery(e)) sb.AppendLine($"COLLECT:   {Money(e.Total, e.Currency)} in cash from the customer on delivery.");
        return sb.ToString();
    }

    /// <summary>Addresses from Email:OrderAlertTo (comma or semicolon separated). Empty = no owner alert.</summary>
    public IReadOnlyList<string> OwnerRecipients() => (config["Email:OrderAlertTo"] ?? "")
        .Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Where(a => a.Contains('@')).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    public async Task OnOrderConfirmedAsync(OrderConfirmed e, CancellationToken ct)
    {
        await SendAsync(e.UserId, e.OrderId, "order-confirmed", e.UserEmail, "Your Nexus Commerce order is confirmed", BuildConfirmationBody(e), ct);

        var owners = OwnerRecipients();
        if (owners.Count == 0) { logger.LogInformation("Email:OrderAlertTo is not set; no store-owner alert for order {OrderId}.", e.OrderId); return; }
        var subject = BuildOwnerSubject(e);
        var body = BuildOwnerBody(e);
        foreach (var to in owners) await SendAsync(StoreOwnerUserId, e.OrderId, "owner-new-order", to, subject, body, ct);
    }

    public async Task OnOrderCancelledAsync(OrderCancelled e, CancellationToken ct) =>
        await SendAsync(e.UserId, e.OrderId, "order-cancelled", e.UserEmail, "Your Nexus Commerce order was cancelled",
            $"Order {e.OrderId} was cancelled.\nReason: {e.Reason}\nNo charge remains on this order.", ct);

    /// <summary>
    /// Sends one email and records the attempt. Every failure is recorded as a Failed notification: a mail problem
    /// must never throw out of the handler, because that dead-letters the order event and the customer never hears
    /// about a paid order.
    /// </summary>
    private async Task SendAsync(Guid userId, Guid orderId, string kind, string to, string subject, string body, CancellationToken ct)
    {
        EmailResult result;
        try
        {
            result = await sender.SendAsync(new EmailMessage(to, subject, body), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Sending {Kind} to {To} failed; the order flow continues.", kind, to);
            result = new EmailResult("Failed", "unknown", ex.Message.Length > 300 ? ex.Message[..300] : ex.Message);
        }
        db.Notifications.Add(new NotificationRecord
        {
            UserId = userId, OrderId = orderId, Kind = kind, ToEmail = to, Subject = subject, Body = body,
            Status = result.Status, Provider = result.Provider, Error = result.Error
        });
    }
}
