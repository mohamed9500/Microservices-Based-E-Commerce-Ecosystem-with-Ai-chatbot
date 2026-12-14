namespace Nexus.Payments.Domain;

/// <summary>
/// Pending: legacy/unused initial value. AwaitingCustomer: hosted checkout (Paymob) waiting for the customer to pay.
/// Authorized: money taken/authorised. Failed: declined or not configured. Voided: cancelled before any charge.
/// Expired: the customer did not pay inside the pay window and the order was cancelled.
/// RefundRequired: the customer paid on Paymob but the order was cancelled afterwards (or paid twice); refund it
/// from the Paymob dashboard.
/// </summary>
public enum PaymentStatus { Pending, Authorized, Failed, Voided, AwaitingCustomer, RefundRequired,
    /// <summary>The pay window ran out before the customer paid; the order was cancelled and its stock released.</summary>
    Expired,
    /// <summary>Cash on delivery: the order is confirmed, the courier collects the money when it arrives.</summary>
    CollectOnDelivery }

/// <summary>A payment intent for one order. Contains no card data of any kind.</summary>
public sealed class Payment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrderId { get; set; }
    public Guid UserId { get; set; }
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "USD";
    public string Provider { get; set; } = "";
    public bool IsMock { get; set; }
    /// <summary>mock_success | mock_decline | paymob_card</summary>
    public string? PaymentMethod { get; set; }
    /// <summary>Mock: mock reference. Paymob: the intention id of the latest checkout attempt.</summary>
    public string? ProviderReference { get; set; }
    /// <summary>Paymob: the order id Paymob created for the latest checkout attempt (intention_order_id).</summary>
    public long? ProviderOrderId { get; set; }
    /// <summary>Paymob: the id of the successful transaction.</summary>
    public string? ProviderTransactionId { get; set; }
    /// <summary>Paymob: a second, different transaction that also paid this order. It has to be refunded.</summary>
    public string? DuplicateTransactionId { get; set; }
    /// <summary>Exact amount (in cents) and currency sent to the hosted checkout; callbacks must match it.</summary>
    public long? ChargedAmountCents { get; set; }
    public string? ChargedCurrency { get; set; }
    public PaymentStatus Status { get; set; } = PaymentStatus.Pending;
    public string? FailureReason { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed record PaymentDto(Guid Id, Guid OrderId, decimal Amount, string Currency, string Provider, bool IsMock,
    string Status, string? FailureReason, DateTime CreatedAtUtc, string Notice,
    string? PaymentMethod = null, bool CanPay = false, decimal? ChargedAmount = null, string? ChargedCurrency = null,
    DateTime? PayBeforeUtc = null, bool TestMode = false, string? DuplicateTransactionId = null);

public static class PaymentMapping
{
    public static PaymentDto ToDto(this Payment p, bool testMode = false, TimeSpan? payWindow = null) => new(p.Id, p.OrderId, p.Amount, p.Currency,
        p.Provider, p.IsMock, p.Status.ToString(), p.FailureReason, p.CreatedAtUtc,
        p.IsMock ? "MOCK PAYMENT - simulated for development. No real money was charged."
            : p.Status == PaymentStatus.CollectOnDelivery ? "Cash on delivery: pay the courier in cash when the order arrives. Nothing was charged online."
            : p.Status == PaymentStatus.Expired ? "The time to pay ran out and the order was cancelled. Nothing was charged."
            : p.Status == PaymentStatus.RefundRequired ? "This payment has to be refunded from the Paymob dashboard."
            : testMode ? "Paymob TEST mode - pay with a Paymob test card. No real money is charged." : "",
        p.PaymentMethod,
        p.Status == PaymentStatus.AwaitingCustomer,
        p.ChargedAmountCents is { } c ? c / 100m : null,
        p.ChargedCurrency,
        p.Status == PaymentStatus.AwaitingCustomer && payWindow is { } w ? p.CreatedAtUtc + w : null,
        testMode && !p.IsMock,
        p.DuplicateTransactionId);
}
