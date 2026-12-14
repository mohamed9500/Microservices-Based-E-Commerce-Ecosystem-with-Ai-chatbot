namespace Nexus.Payments.Providers;

/// <summary>
/// Checks the Paymob settings once, at startup. A store that offers card payments with a missing exchange rate or a
/// broken return URL used to fail later: the customer placed the order, the stock was reserved, and only then did
/// the charge fail. Failing here instead tells the operator which setting to fix, before anyone can order.
/// </summary>
public static class PaymobConfigValidator
{
    public static IReadOnlyList<string> Problems(PaymobOptions o, string storeCurrency)
    {
        var problems = new List<string>();
        if (!o.Enabled) return problems; // card payments are simply not offered

        if (!string.Equals((o.Currency ?? "").Trim(), (storeCurrency ?? "").Trim(), StringComparison.OrdinalIgnoreCase) && o.ExchangeRate <= 0)
            problems.Add($"The store prices in {storeCurrency} but Paymob charges {o.Currency}: set Payments:Paymob:ExchangeRate (PAYMOB_EXCHANGE_RATE) to the current rate, above 0.");
        if (string.IsNullOrWhiteSpace(o.ReturnUrl))
            problems.Add("Payments:Paymob:ReturnUrl is empty: the customer would never come back to the store after paying (PAYMOB_RETURN_URL).");
        else if (!Uri.TryCreate(o.ReturnUrl, UriKind.Absolute, out _))
            problems.Add($"Payments:Paymob:ReturnUrl '{o.ReturnUrl}' is not an absolute URL (PAYMOB_RETURN_URL).");
        if (string.IsNullOrWhiteSpace(o.FrontendUrl))
            problems.Add("Payments:Paymob:FrontendUrl is empty: the customer cannot be sent back to the order page (STOREFRONT_URL).");
        if (!Uri.TryCreate(o.ApiBaseUrl, UriKind.Absolute, out _))
            problems.Add($"Payments:Paymob:ApiBaseUrl '{o.ApiBaseUrl}' is not an absolute URL.");
        if (o.ExpireAfterMinutes is < 5 or > 24 * 60)
            problems.Add($"Payments:Paymob:ExpireAfterMinutes is {o.ExpireAfterMinutes}; it must be between 5 and 1440 minutes (PAYMOB_PAY_WINDOW_MINUTES).");
        return problems;
    }

    /// <summary>Throws with every problem at once, so the operator fixes them in one pass.</summary>
    public static void ValidateOrThrow(PaymobOptions o, string storeCurrency)
    {
        var problems = Problems(o, storeCurrency);
        if (problems.Count == 0) return;
        throw new InvalidOperationException(
            "Paymob card payments are enabled but not configured correctly:" + Environment.NewLine +
            " - " + string.Join(Environment.NewLine + " - ", problems) + Environment.NewLine +
            "Fix these settings, or remove the Paymob keys to offer cash on delivery only.");
    }
}
