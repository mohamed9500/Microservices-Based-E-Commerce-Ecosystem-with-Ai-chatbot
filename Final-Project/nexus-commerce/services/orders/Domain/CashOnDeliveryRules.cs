using Nexus.BuildingBlocks.Web;

namespace Nexus.Orders.Domain;

/// <summary>
/// Cash on delivery is an unsecured sale: the store ships the goods before any money arrives, so the order has to
/// be one the store can actually collect. These rules are checked when the order is placed, before any stock is
/// reserved, so a refused order costs nothing.
/// </summary>
public static class CashOnDeliveryRules
{
    /// <summary>Throws a 400 with the field the customer has to fix.</summary>
    public static void Validate(decimal total, decimal maxTotal, string? phone, bool phoneConfirmed)
    {
        if (!phoneConfirmed)
            throw new ValidationFailedException("phoneConfirmed",
                "Confirm your phone number before choosing cash on delivery: the courier calls it before delivery.");
        if (!IsReachablePhone(phone))
            throw new ValidationFailedException("phone",
                "Cash on delivery needs a phone number the courier can call: 8 to 15 digits, no letters.");
        if (maxTotal > 0 && total > maxTotal)
            throw new ValidationFailedException("paymentMethod",
                $"Cash on delivery is only available for orders up to {maxTotal:0.00}. Please pay by card for this order.");
    }

    /// <summary>Digits only (spaces, dashes, dots, brackets and a leading + are ignored), 8 to 15 digits.</summary>
    public static bool IsReachablePhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone)) return false;
        var digits = 0;
        foreach (var c in phone.Trim())
        {
            if (char.IsDigit(c)) digits++;
            else if (c is ' ' or '-' or '.' or '(' or ')' or '+') continue;
            else return false;
        }
        return digits is >= 8 and <= 15;
    }
}
