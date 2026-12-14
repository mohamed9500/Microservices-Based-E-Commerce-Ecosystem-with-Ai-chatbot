using Microsoft.EntityFrameworkCore;
using Nexus.Cart.Data;
using Nexus.Contracts.Events;

namespace Nexus.Cart.Messaging;

/// <summary>
/// Empties the cart once the order is confirmed, not when it is placed. A card payment that is declined, abandoned
/// or expires must not lose what the customer picked: they should find their basket exactly as they left it and be
/// able to try again. Only the products that are in the order are removed, so anything added while the payment was
/// in progress stays.
/// </summary>
public sealed class CartCleanup(CartDb db)
{
    public async Task OnOrderConfirmedAsync(OrderConfirmed e, CancellationToken ct)
    {
        var ordered = e.Items.Select(i => i.ProductId).Distinct().ToList();
        if (ordered.Count == 0) return;
        var rows = await db.Items.Where(i => i.UserId == e.UserId && ordered.Contains(i.ProductId)).ToListAsync(ct);
        db.Items.RemoveRange(rows);
    }
}
