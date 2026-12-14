using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Nexus.BuildingBlocks.Messaging;
using Nexus.Contracts;
using Nexus.Contracts.Events;
using Nexus.Payments.Data;
using Nexus.Payments.Domain;
using Nexus.Payments.Providers;

namespace Nexus.Payments.Messaging;

public sealed class PaymentHandlers(PaymentDb db, PaymentPolicy policy, IPaymentProvider provider, IOptions<PaymobOptions> paymob,
    ILogger<PaymentHandlers> logger)
{
    /// <summary>Provider name stored on cash-on-delivery payments.</summary>
    public const string CashOnDeliveryProvider = "cod";

    public async Task OnInventoryReservedAsync(InventoryReserved e, CancellationToken ct)
    {
        if (await db.Payments.AnyAsync(p => p.OrderId == e.OrderId, ct)) return; // already handled

        if (PaymentMethods.IsHosted(e.PaymentMethod))
        {
            // Card payment on Paymob's page: wait for the customer. Nothing is published until Paymob reports the result.
            var hosted = new Payment
            {
                OrderId = e.OrderId, UserId = e.UserId, Amount = e.Total, Currency = e.Currency,
                Provider = "paymob", IsMock = false, PaymentMethod = e.PaymentMethod
            };
            db.Payments.Add(hosted);
            if (paymob.Value.Enabled) hosted.Status = PaymentStatus.AwaitingCustomer;
            else
            {
                hosted.Status = PaymentStatus.Failed;
                hosted.FailureReason = "Card payments are not configured on this store.";
                db.EnqueueEvent(new PaymentFailed(e.OrderId, hosted.FailureReason));
            }
            return;
        }

        if (PaymentMethods.IsCashOnDelivery(e.PaymentMethod))
        {
            // Cash on delivery: nothing to charge now. The order is confirmed and the courier collects the total.
            var cod = new Payment
            {
                OrderId = e.OrderId, UserId = e.UserId, Amount = e.Total, Currency = e.Currency,
                Provider = CashOnDeliveryProvider, IsMock = false, PaymentMethod = e.PaymentMethod,
                Status = PaymentStatus.CollectOnDelivery
            };
            db.Payments.Add(cod);
            db.EnqueueEvent(new PaymentAuthorized(e.OrderId, cod.Id, e.Total, e.Currency, CashOnDeliveryProvider));
            return;
        }

        // Simulated methods must never confirm an order on a live store: refuse them here, whatever the client asked
        // for, and fail the payment so the order is cancelled and its stock released.
        if (policy.Refuse(e.PaymentMethod) is { } refusal)
        {
            var refused = new Payment
            {
                OrderId = e.OrderId, UserId = e.UserId, Amount = e.Total, Currency = e.Currency,
                Provider = provider.Name, IsMock = true, PaymentMethod = e.PaymentMethod,
                Status = PaymentStatus.Failed, FailureReason = refusal
            };
            db.Payments.Add(refused);
            db.EnqueueEvent(new PaymentFailed(e.OrderId, refusal));
            logger.LogWarning("Refused simulated payment method {Method} for order {OrderId}: demo payments are switched off.",
                e.PaymentMethod, e.OrderId);
            return;
        }

        var payment = new Payment
        {
            OrderId = e.OrderId, UserId = e.UserId, Amount = e.Total, Currency = e.Currency,
            Provider = provider.Name, IsMock = provider.IsMock, PaymentMethod = e.PaymentMethod
        };
        var result = await provider.AuthorizeAsync(new PaymentRequest(e.OrderId, e.Total, e.Currency, e.PaymentMethod), ct);
        payment.UpdatedAtUtc = DateTime.UtcNow;
        db.Payments.Add(payment);
        if (result.Succeeded)
        {
            payment.Status = PaymentStatus.Authorized;
            payment.ProviderReference = result.Reference;
            db.EnqueueEvent(new PaymentAuthorized(e.OrderId, payment.Id, e.Total, e.Currency, provider.Name, e.Total, e.Currency));
        }
        else
        {
            payment.Status = PaymentStatus.Failed;
            payment.FailureReason = result.FailureReason;
            db.EnqueueEvent(new PaymentFailed(e.OrderId, result.FailureReason ?? "Payment declined"));
        }
    }

    /// <summary>Order cancelled: void a mock authorisation, close an unpaid card checkout or cash-on-delivery order, flag a paid card order for refund.</summary>
    public async Task OnOrderCancelledAsync(OrderCancelled e, CancellationToken ct)
    {
        var payment = await db.Payments.FirstOrDefaultAsync(p => p.OrderId == e.OrderId, ct);
        if (payment == null) return;
        switch (payment.Status)
        {
            case PaymentStatus.AwaitingCustomer:
                payment.Status = PaymentStatus.Voided;
                payment.FailureReason = "Order cancelled before payment.";
                break;
            case PaymentStatus.CollectOnDelivery:
                payment.Status = PaymentStatus.Voided;
                payment.FailureReason = "Cash-on-delivery order cancelled; nothing to collect.";
                break;
            case PaymentStatus.Authorized when payment.Provider == "paymob":
                // Paymob card payments are captured immediately; the refund is done from the Paymob dashboard.
                payment.Status = PaymentStatus.RefundRequired;
                payment.FailureReason = "Order cancelled after payment. Refund this transaction from the Paymob dashboard.";
                logger.LogWarning("Order {OrderId} was cancelled after a Paymob payment; refund transaction {TransactionId}.", e.OrderId, payment.ProviderTransactionId);
                break;
            case PaymentStatus.Authorized:
                if (payment.ProviderReference != null) await provider.VoidAsync(payment.ProviderReference, ct);
                payment.Status = PaymentStatus.Voided;
                break;
            default:
                return;
        }
        payment.UpdatedAtUtc = DateTime.UtcNow;
    }
}
