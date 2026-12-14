namespace Nexus.Contracts.Events;

/// <summary>
/// Published when the money is secured (card charged, cash-on-delivery accepted, mock authorised).
/// ChargedAmount/ChargedCurrency are the amount and currency the provider actually charged, which can differ from
/// the order currency (the store prices in USD, Paymob charges EGP). They are optional (additive, still v1): older
/// publishers leave them null and consumers must cope with that.
/// </summary>
[EventContract("payment.authorized", 1)]
public sealed record PaymentAuthorized(Guid OrderId, Guid PaymentId, decimal Amount, string Currency, string Provider,
    decimal? ChargedAmount = null, string? ChargedCurrency = null);

[EventContract("payment.failed", 1)]
public sealed record PaymentFailed(Guid OrderId, string Reason);
