using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Nexus.BuildingBlocks.Messaging;
using Nexus.BuildingBlocks.Web;
using Nexus.Contracts.Events;
using Nexus.Payments.Data;
using Nexus.Payments.Domain;
using Nexus.Payments.Providers;

namespace Nexus.Payments.Services;

/// <summary>Billing details the customer's browser sends when starting a card payment (never an amount).</summary>
public sealed record StartCheckoutRequest(string? FullName, string? Phone, string? Street, string? City, string? Country, string? PostalCode);

public sealed record CheckoutStarted(string CheckoutUrl);

public enum CallbackOutcome { Ignored, Paid, Declined, PaidAfterCancel, DuplicatePayment }

public sealed record CallbackResult(CallbackOutcome Outcome, Guid? OrderId);

/// <summary>
/// Paymob hosted checkout: starts a checkout for an order that is waiting for the customer, and applies
/// signed transaction results (webhook or browser redirect) exactly once. Amounts always come from the
/// database, never from the browser; a callback whose amount or currency differs is ignored.
/// </summary>
public sealed class PaymobCheckoutService(PaymentDb db, IPaymobClient paymob, IOptions<PaymobOptions> options, ILogger<PaymobCheckoutService> logger)
{
    private readonly PaymobOptions _o = options.Value;

    public async Task<CheckoutStarted> StartAsync(Guid orderId, Guid userId, string email, string displayName, StartCheckoutRequest? req, CancellationToken ct)
    {
        if (!_o.Enabled) throw new ConflictException("Card payments are not configured on this store.");
        var p = await db.Payments.FirstOrDefaultAsync(x => x.OrderId == orderId && x.UserId == userId, ct)
                ?? throw new NotFoundException("This order is not ready for payment yet. Please wait a moment and try again.");
        if (p.Status != PaymentStatus.AwaitingCustomer)
            throw new ConflictException(p.Status == PaymentStatus.Authorized ? "This order is already paid." : $"This payment can no longer be paid (status: {p.Status}).");
        if (DateTime.UtcNow - p.CreatedAtUtc > _o.PayWindow)
            throw new ConflictException("The time to pay for this order has run out. Please place the order again.");

        (long cents, string currency) charge;
        try { charge = _o.ToChargeAmount(p.Amount, p.Currency); }
        catch (PaymobException ex) { logger.LogError("Paymob configuration problem: {Message}", ex.Message); throw new ConflictException("Card payments are not configured correctly on this store."); }

        var name = string.IsNullOrWhiteSpace(req?.FullName) ? displayName : req!.FullName!.Trim();
        var parts = name.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var billing = new PaymobBilling(parts.ElementAtOrDefault(0) ?? "Customer", parts.ElementAtOrDefault(1) ?? "NA", email,
            req?.Phone ?? "", req?.Street ?? "", req?.City ?? "", req?.Country ?? "", req?.PostalCode ?? "");

        // A new reference per attempt (Paymob wants it unique); the first 32 characters are always our payment id.
        var reference = $"{p.Id:N}-{DateTime.UtcNow:yyyyMMddHHmmssfff}";
        PaymobIntention intention;
        try
        {
            intention = await paymob.CreateIntentionAsync(new PaymobIntentionRequest(charge.cents, charge.currency, reference,
                $"Order {orderId.ToString("N")[..8].ToUpperInvariant()}", billing), ct);
        }
        catch (PaymobException ex) { throw new ConflictException(ex.Message); }

        p.ProviderReference = intention.IntentionId;
        p.ProviderOrderId = intention.IntentionOrderId;
        p.ChargedAmountCents = charge.cents;
        p.ChargedCurrency = charge.currency;
        p.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Paymob checkout started for order {OrderId} ({Cents} {Currency})", orderId, charge.cents, charge.currency);
        return new CheckoutStarted(paymob.BuildCheckoutUrl(intention.ClientSecret));
    }

    /// <summary>Applies a transaction whose HMAC was already verified. Saves its own changes. Safe to call twice.</summary>
    public async Task<CallbackResult> ApplyAsync(PaymobTransaction t, CancellationToken ct)
    {
        var p = await FindAsync(t, ct);
        if (p == null)
        {
            logger.LogWarning("Paymob transaction {TransactionId} does not match any payment; ignored.", t.TransactionId);
            return new CallbackResult(CallbackOutcome.Ignored, null);
        }
        if (t.Pending) return new CallbackResult(CallbackOutcome.Ignored, p.OrderId);
        if (p.ChargedAmountCents != t.AmountCents || !string.Equals(p.ChargedCurrency, t.Currency, StringComparison.OrdinalIgnoreCase))
        {
            logger.LogWarning("Paymob transaction {TransactionId} for order {OrderId}: amount {Got} {GotCur} differs from expected {Exp} {ExpCur}; ignored.",
                t.TransactionId, p.OrderId, t.AmountCents, t.Currency, p.ChargedAmountCents, p.ChargedCurrency);
            return new CallbackResult(CallbackOutcome.Ignored, p.OrderId);
        }
        var paid = t.Success && !t.IsVoided && !t.IsRefunded;

        if (paid && p.Status == PaymentStatus.AwaitingCustomer)
        {
            p.Status = PaymentStatus.Authorized;
            p.ProviderTransactionId = t.TransactionId;
            p.FailureReason = null;
            p.UpdatedAtUtc = DateTime.UtcNow;
            db.EnqueueEvent(new PaymentAuthorized(p.OrderId, p.Id, p.Amount, p.Currency, "paymob",
                p.ChargedAmountCents is { } cents ? cents / 100m : null, p.ChargedCurrency));
            await db.SaveChangesAsync(ct);
            logger.LogInformation("Paymob payment received for order {OrderId} (transaction {TransactionId}, charged {Cents} {Currency})",
                p.OrderId, t.TransactionId, p.ChargedAmountCents, p.ChargedCurrency);
            return new CallbackResult(CallbackOutcome.Paid, p.OrderId);
        }
        if (paid && p.Status is PaymentStatus.Voided or PaymentStatus.Failed or PaymentStatus.Expired)
        {
            // Paid after the order was cancelled or expired: the money must go back to the customer.
            p.Status = PaymentStatus.RefundRequired;
            p.ProviderTransactionId = t.TransactionId;
            p.FailureReason = "Paid after the order was cancelled. Refund this transaction from the Paymob dashboard.";
            p.UpdatedAtUtc = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            logger.LogWarning("Order {OrderId} was paid on Paymob after it was cancelled; refund transaction {TransactionId}.", p.OrderId, t.TransactionId);
            return new CallbackResult(CallbackOutcome.PaidAfterCancel, p.OrderId);
        }
        if (paid && p.Status == PaymentStatus.Authorized && IsDifferentTransaction(t, p))
        {
            // A second, different transaction paid an order that was already paid: the customer was charged twice.
            // Silence here used to mean the money was kept with no record and no refund, so flag it loudly.
            p.Status = PaymentStatus.RefundRequired;
            p.DuplicateTransactionId = t.TransactionId;
            p.FailureReason = $"A second payment ({t.TransactionId}) was received for an already paid order. Refund this transaction from the Paymob dashboard.";
            p.UpdatedAtUtc = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            logger.LogError("Order {OrderId} was paid twice on Paymob: first {First}, then {Second}. Refund the second transaction.",
                p.OrderId, p.ProviderTransactionId, t.TransactionId);
            return new CallbackResult(CallbackOutcome.DuplicatePayment, p.OrderId);
        }
        if (paid) return new CallbackResult(CallbackOutcome.Paid, p.OrderId); // duplicate callback for a payment already applied

        if (p.Status == PaymentStatus.AwaitingCustomer)
        {
            // Declined: keep the order open so the customer can try another card until the pay window ends.
            p.FailureReason = "The last card payment attempt was declined.";
            p.UpdatedAtUtc = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
        }
        return new CallbackResult(CallbackOutcome.Declined, p.OrderId);
    }

    /// <summary>Cancels card orders whose customer never paid, so their reserved stock is released.</summary>
    public async Task<int> ExpireUnpaidAsync(CancellationToken ct)
    {
        var cutoff = DateTime.UtcNow - _o.PayWindow;
        var stale = await db.Payments.Where(p => p.Status == PaymentStatus.AwaitingCustomer && p.CreatedAtUtc < cutoff).Take(50).ToListAsync(ct);
        foreach (var p in stale)
        {
            p.Status = PaymentStatus.Expired;
            p.FailureReason = $"Not paid within {(int)_o.PayWindow.TotalMinutes} minutes.";
            p.UpdatedAtUtc = DateTime.UtcNow;
            db.EnqueueEvent(new PaymentFailed(p.OrderId, p.FailureReason));
        }
        if (stale.Count > 0) await db.SaveChangesAsync(ct);
        return stale.Count;
    }

    /// <summary>The order a callback belongs to, so a failed browser return can still land on the customer's order.</summary>
    public async Task<Guid?> FindOrderIdAsync(PaymobTransaction t, CancellationToken ct) => (await FindAsync(t, ct))?.OrderId;

    private static bool IsDifferentTransaction(PaymobTransaction t, Payment p) =>
        !string.IsNullOrEmpty(t.TransactionId) && !string.IsNullOrEmpty(p.ProviderTransactionId) &&
        !string.Equals(t.TransactionId, p.ProviderTransactionId, StringComparison.Ordinal);

    private async Task<Payment?> FindAsync(PaymobTransaction t, CancellationToken ct)
    {
        if (t.MerchantOrderId is { Length: >= 32 } m && Guid.TryParseExact(m[..32], "N", out var paymentId))
        {
            var byRef = await db.Payments.FirstOrDefaultAsync(p => p.Id == paymentId && p.Provider == "paymob", ct);
            if (byRef != null) return byRef;
        }
        if (t.PaymobOrderId is { } oid)
            return await db.Payments.FirstOrDefaultAsync(p => p.ProviderOrderId == oid && p.Provider == "paymob", ct);
        return null;
    }
}

/// <summary>
/// Runs the expiry sweep every minute. It runs whether or not Paymob is configured: a store whose Paymob keys were
/// removed after orders were already waiting for a card payment must still release that stock.
/// </summary>
public sealed class PaymobExpiryService(IServiceScopeFactory scopes, IOptions<PaymobOptions> options, ILogger<PaymobExpiryService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
            logger.LogInformation("Paymob is not configured; the unpaid-order sweep still runs for any payment already waiting for a card.");
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                using var scope = scopes.CreateScope();
                var n = await scope.ServiceProvider.GetRequiredService<PaymobCheckoutService>().ExpireUnpaidAsync(stoppingToken);
                if (n > 0) logger.LogInformation("Cancelled {Count} unpaid card order(s).", n);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Unpaid-order sweep failed; will retry.");
            }
        }
    }
}
