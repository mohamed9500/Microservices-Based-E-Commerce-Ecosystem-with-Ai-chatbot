using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Nexus.BuildingBlocks.Auth;
using Nexus.BuildingBlocks.Web;
using Nexus.Contracts;
using Nexus.Payments.Data;
using Nexus.Payments.Domain;
using Nexus.Payments.Providers;
using Nexus.Payments.Services;

namespace Nexus.Payments.Endpoints;

public static class PaymentEndpoints
{
    public static void MapPaymentEndpoints(this WebApplication app)
    {
        // Which payment methods the checkout page may offer.
        app.MapGet("/api/payments/methods", (IOptions<PaymobOptions> po) =>
        {
            var o = po.Value;
            var methods = new List<object>
            {
                new { id = PaymentMethods.MockSuccess, kind = "mock" },
                new { id = PaymentMethods.MockDecline, kind = "mock" }
            };
            methods.Insert(0, new { id = PaymentMethods.CashOnDelivery, kind = "cod" });
            if (o.Enabled) methods.Insert(0, new { id = PaymentMethods.PaymobCard, kind = "card" });
            return Results.Ok(new { methods, paymob = new { enabled = o.Enabled, testMode = o.Enabled && o.TestMode, currency = o.Currency } });
        }).WithTags("Payments").RequireAuthorization("authenticated");

        app.MapGet("/api/payments/order/{orderId:guid}", async (Guid orderId, HttpContext http, PaymentDb db, IOptions<PaymobOptions> po, CancellationToken ct) =>
        {
            var p = await db.Payments.AsNoTracking().FirstOrDefaultAsync(x => x.OrderId == orderId, ct);
            // Owners and admins only; everyone else gets 404 (no information leak).
            if (p == null || (p.UserId != http.User.GetUserId() && !http.User.IsAdmin())) throw new NotFoundException("Payment not found.");
            return Results.Ok(p.ToDto(po.Value.TestMode, po.Value.PayWindow));
        }).WithTags("Payments").RequireAuthorization("authenticated");

        // Starts (or restarts) the Paymob card payment for the caller's own order; returns the hosted page to open.
        app.MapPost("/api/payments/order/{orderId:guid}/checkout", async (Guid orderId, StartCheckoutRequest? req, HttpContext http,
            PaymobCheckoutService checkout, CancellationToken ct) =>
        {
            var started = await checkout.StartAsync(orderId, http.User.GetUserId(), http.User.GetEmail(), http.User.GetDisplayName(), req, ct);
            return Results.Ok(started);
        }).WithTags("Payments").RequireAuthorization("authenticated");

        // Paymob "transaction processed" callback (server to server). Trusted only after HMAC verification.
        app.MapPost("/api/payments/paymob/webhook", async (HttpContext http, PaymobCheckoutService checkout, IOptions<PaymobOptions> po,
            ILoggerFactory lf, CancellationToken ct) =>
        {
            var log = lf.CreateLogger("Paymob.Webhook");
            JsonDocument doc;
            try { doc = await JsonDocument.ParseAsync(http.Request.Body, cancellationToken: ct); }
            catch (JsonException) { return Results.BadRequest(); }
            using (doc)
            {
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("obj", out var obj) || obj.ValueKind != JsonValueKind.Object)
                    return Results.Ok(); // not a transaction callback
                var type = root.TryGetProperty("type", out var t) ? t.GetString() : null;
                if (!string.Equals(type, "TRANSACTION", StringComparison.OrdinalIgnoreCase)) return Results.Ok();
                if (!PaymobCallbacks.Verify(PaymobCallbacks.ConcatFromObject(obj), http.Request.Query["hmac"], po.Value.HmacSecret))
                {
                    log.LogWarning("Rejected a Paymob callback with an invalid HMAC.");
                    return Results.Unauthorized();
                }
                await checkout.ApplyAsync(PaymobCallbacks.ParseObject(obj), ct);
                return Results.Ok();
            }
        }).WithTags("Payments: Paymob").AllowAnonymous();

        // Paymob sends the customer's browser here after the payment page. Verified like the webhook, then the
        // customer is sent to the order confirmation page (or back to the order page if the card was declined).
        app.MapGet("/api/payments/paymob/return", async (HttpContext http, PaymobCheckoutService checkout, IOptions<PaymobOptions> po,
            ILoggerFactory lf, CancellationToken ct) =>
        {
            var o = po.Value;
            var front = o.FrontendUrl.TrimEnd('/');
            string? Q(string k) => http.Request.Query.TryGetValue(k, out var v) ? v.ToString() : null;
            if (!PaymobCallbacks.Verify(PaymobCallbacks.ConcatFromQuery(Q), Q("hmac"), o.HmacSecret))
            {
                lf.CreateLogger("Paymob.Return").LogWarning("Rejected a Paymob redirect with an invalid HMAC.");
                return Results.Redirect($"{front}/orders?payment=invalid");
            }
            var t = PaymobCallbacks.ParseQuery(Q);
            var result = await checkout.ApplyAsync(t, ct);
            if (result.OrderId is not { } id) return Results.Redirect($"{front}/orders");
            var status = t.Pending ? "pending" : result.Outcome switch
            {
                CallbackOutcome.Paid or CallbackOutcome.PaidAfterCancel => "success",
                CallbackOutcome.Declined => "failed",
                _ => t.Success ? "success" : "failed"
            };
            // Paid (or still being confirmed by Paymob): the "payment successful" page, which waits for the order to be
            // confirmed. Declined, or paid after the order was already cancelled: the order page, which explains it.
            var toConfirmation = t.Pending || result.Outcome == CallbackOutcome.Paid;
            return Results.Redirect(toConfirmation ? $"{front}/order-confirmation/{id}?payment={status}" : $"{front}/orders/{id}?payment={status}");
        }).WithTags("Payments: Paymob").AllowAnonymous();

        app.MapGet("/api/admin/payments", async (PaymentDb db, IOptions<PaymobOptions> po, string? status, int? page, int? pageSize, CancellationToken ct) =>
        {
            var q = db.Payments.AsNoTracking().AsQueryable();
            if (Enum.TryParse<PaymentStatus>(status, true, out var s)) q = q.Where(p => p.Status == s);
            var result = await q.OrderByDescending(p => p.CreatedAtUtc).ToPagedAsync(page, pageSize, ct, 20, 100);
            return Results.Ok(result.Map(p => p.ToDto(po.Value.TestMode, po.Value.PayWindow)));
        }).WithTags("Admin: Payments").RequireAuthorization("admin");
    }
}
