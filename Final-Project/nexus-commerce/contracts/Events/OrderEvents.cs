namespace Nexus.Contracts.Events;

public sealed record OrderLine(Guid ProductId, string Sku, string Name, int Quantity, decimal UnitPrice);

/// <summary>Published by Orders when a customer places an order (saga start).</summary>
[EventContract("order.created", 1)]
public sealed record OrderCreated(
    Guid OrderId, Guid UserId, string UserEmail,
    IReadOnlyList<OrderLine> Items, decimal Total, string Currency, string PaymentMethod);

/// <summary>
/// Published by Orders once payment is authorized. The fields after Items are optional (additive, still v1):
/// older publishers leave them null, and consumers must cope with that.
/// ChargedAmount/ChargedCurrency are what the payment provider actually charged, when it differs from the order
/// currency (e.g. a USD order charged in EGP), so receipts and emails can show the real amount.
/// </summary>
[EventContract("order.confirmed", 1)]
public sealed record OrderConfirmed(
    Guid OrderId, Guid UserId, string UserEmail, decimal Total, string Currency,
    IReadOnlyList<OrderLine> Items,
    string? CustomerName = null, string? ShippingAddress = null, string? Phone = null,
    string? PaymentMethod = null, decimal? Subtotal = null, decimal? ShippingFee = null,
    decimal? ChargedAmount = null, string? ChargedCurrency = null);

/// <summary>Published by Orders when an order is cancelled (customer, payment failure, ...).</summary>
[EventContract("order.cancelled", 1)]
public sealed record OrderCancelled(Guid OrderId, Guid UserId, string UserEmail, string Reason);
