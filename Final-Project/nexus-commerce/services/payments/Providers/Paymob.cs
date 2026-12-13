using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Nexus.Payments.Providers;

/// <summary>
/// Paymob (Egypt) settings, section "Payments:Paymob". Card payments are offered only when all four
/// credentials are set. Test-mode keys (egy_sk_test_...) never move real money.
/// </summary>
public sealed class PaymobOptions
{
    public string SecretKey { get; set; } = "";
    public string PublicKey { get; set; } = "";
    public string HmacSecret { get; set; } = "";
    /// <summary>Card integration id(s) from the Paymob dashboard, comma separated (e.g. "123456").</summary>
    public string IntegrationIds { get; set; } = "";
    public string ApiBaseUrl { get; set; } = "https://accept.paymob.com";
    /// <summary>Unified Checkout page; publicKey and clientSecret are appended as query parameters.</summary>
    public string CheckoutUrl { get; set; } = "https://eg.checkout.paymob.com/";
    /// <summary>Currency of the Paymob account (EGP for Egyptian accounts).</summary>
    public string Currency { get; set; } = "EGP";
    /// <summary>Used when the store currency differs from Currency: amount charged = order total x rate.</summary>
    public decimal ExchangeRate { get; set; }
    /// <summary>Where Paymob sends the customer's browser after paying (this service's /api/payments/paymob/return, through the gateway).</summary>
    public string ReturnUrl { get; set; } = "http://localhost:3000/api/payments/paymob/return";
    /// <summary>Optional public URL of /api/payments/paymob/webhook (e.g. an ngrok URL). Empty = use the URL set in the Paymob dashboard.</summary>
    public string NotificationUrl { get; set; } = "";
    /// <summary>Storefront base URL; the return endpoint redirects the customer to {FrontendUrl}/orders/{id}.</summary>
    public string FrontendUrl { get; set; } = "http://localhost:3000";
    /// <summary>
    /// Unpaid card orders are cancelled (and their stock released) after this many minutes. It has to cover the time
    /// the customer spends on Paymob's page, so the default is an hour, not half of it.
    /// </summary>
    public int ExpireAfterMinutes { get; set; } = 60;

    public long[] ParsedIntegrationIds => IntegrationIds
        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(x => long.TryParse(x, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0)
        .Where(v => v > 0).ToArray();

    public bool Enabled => !string.IsNullOrWhiteSpace(SecretKey) && !string.IsNullOrWhiteSpace(PublicKey)
                           && !string.IsNullOrWhiteSpace(HmacSecret) && ParsedIntegrationIds.Length > 0;

    public bool TestMode => SecretKey.Contains("_test_", StringComparison.OrdinalIgnoreCase);
    public TimeSpan PayWindow => TimeSpan.FromMinutes(Math.Clamp(ExpireAfterMinutes, 5, 24 * 60));

    /// <summary>Converts an order amount to the Paymob currency, in cents. Throws if no rate is configured.</summary>
    public (long Cents, string Currency) ToChargeAmount(decimal amount, string orderCurrency)
    {
        var target = Currency.Trim().ToUpperInvariant();
        decimal value;
        if (string.Equals(orderCurrency, target, StringComparison.OrdinalIgnoreCase)) value = amount;
        else if (ExchangeRate > 0) value = amount * ExchangeRate;
        else throw new PaymobException($"The store prices are in {orderCurrency} but Paymob charges {target}. Set Payments:Paymob:ExchangeRate (PAYMOB_EXCHANGE_RATE).");
        var cents = (long)Math.Round(value * 100m, 0, MidpointRounding.AwayFromZero);
        if (cents <= 0) throw new PaymobException("Invalid amount.");
        return (cents, target);
    }
}

public sealed class PaymobException(string message) : Exception(message);

public sealed record PaymobBilling(string FirstName, string LastName, string Email, string Phone,
    string Street, string City, string Country, string PostalCode);

public sealed record PaymobIntentionRequest(long AmountCents, string Currency, string SpecialReference, string ItemName, PaymobBilling Billing);

public sealed record PaymobIntention(string IntentionId, string ClientSecret, long? IntentionOrderId);

public interface IPaymobClient
{
    Task<PaymobIntention> CreateIntentionAsync(PaymobIntentionRequest request, CancellationToken ct);
    string BuildCheckoutUrl(string clientSecret);
}

/// <summary>Calls Paymob's Intention API (POST {ApiBaseUrl}/v1/intention/) with the secret key. Server-side only.</summary>
public sealed class PaymobClient(HttpClient http, Microsoft.Extensions.Options.IOptions<PaymobOptions> options, ILogger<PaymobClient> logger) : IPaymobClient
{
    private readonly PaymobOptions _o = options.Value;

    public async Task<PaymobIntention> CreateIntentionAsync(PaymobIntentionRequest r, CancellationToken ct)
    {
        static string Na(string? v, int max = 100) => string.IsNullOrWhiteSpace(v) ? "NA" : (v.Trim().Length > max ? v.Trim()[..max] : v.Trim());
        var b = r.Billing;
        var body = new JsonObject
        {
            ["amount"] = r.AmountCents,
            ["currency"] = r.Currency,
            ["payment_methods"] = new JsonArray(_o.ParsedIntegrationIds.Select(id => (JsonNode)JsonValue.Create(id)!).ToArray()),
            ["items"] = new JsonArray(new JsonObject
            {
                ["name"] = Na(r.ItemName, 50), ["amount"] = r.AmountCents, ["description"] = "Nexus Commerce order", ["quantity"] = 1
            }),
            ["billing_data"] = new JsonObject
            {
                ["first_name"] = Na(b.FirstName), ["last_name"] = Na(b.LastName), ["email"] = Na(b.Email),
                ["phone_number"] = Na(b.Phone, 30), ["street"] = Na(b.Street), ["building"] = "NA", ["floor"] = "NA",
                ["apartment"] = "NA", ["city"] = Na(b.City), ["state"] = Na(b.City), ["country"] = Na(b.Country),
                ["postal_code"] = Na(b.PostalCode, 20)
            },
            ["customer"] = new JsonObject { ["first_name"] = Na(b.FirstName), ["last_name"] = Na(b.LastName), ["email"] = Na(b.Email) },
            ["special_reference"] = r.SpecialReference,
            ["redirection_url"] = _o.ReturnUrl
        };
        if (!string.IsNullOrWhiteSpace(_o.NotificationUrl)) body["notification_url"] = _o.NotificationUrl;

        using var req = new HttpRequestMessage(HttpMethod.Post, $"{_o.ApiBaseUrl.TrimEnd('/')}/v1/intention/")
        {
            Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json")
        };
        req.Headers.Authorization = new AuthenticationHeaderValue("Token", _o.SecretKey);

        HttpResponseMessage res;
        try { res = await http.SendAsync(req, ct); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            logger.LogError(ex, "Paymob is unreachable");
            throw new PaymobException("The payment provider is unreachable. Please try again.");
        }
        using (res)
        {
            var text = await res.Content.ReadAsStringAsync(ct);
            if (!res.IsSuccessStatusCode)
            {
                logger.LogError("Paymob intention failed: HTTP {Status} {Body}", (int)res.StatusCode, text.Length > 500 ? text[..500] : text);
                throw new PaymobException("The payment provider rejected the checkout request.");
            }
            using var doc = JsonDocument.Parse(text);
            var root = doc.RootElement;
            var secret = root.TryGetProperty("client_secret", out var cs) ? cs.GetString() : null;
            if (string.IsNullOrEmpty(secret)) throw new PaymobException("The payment provider returned no client secret.");
            var id = root.TryGetProperty("id", out var idEl) ? JsonText(idEl) : "";
            long? orderId = root.TryGetProperty("intention_order_id", out var oi) && oi.ValueKind == JsonValueKind.Number && oi.TryGetInt64(out var v) ? v : null;
            return new PaymobIntention(id, secret, orderId);
        }
    }

    public string BuildCheckoutUrl(string clientSecret) =>
        $"{_o.CheckoutUrl}{(_o.CheckoutUrl.Contains('?') ? "&" : "?")}publicKey={Uri.EscapeDataString(_o.PublicKey)}&clientSecret={Uri.EscapeDataString(clientSecret)}";

    internal static string JsonText(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.String => e.GetString() ?? "",
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        JsonValueKind.Null or JsonValueKind.Undefined => "",
        _ => e.GetRawText()
    };
}

/// <summary>A Paymob transaction result, from the processed callback (POST JSON) or the redirect (GET query).</summary>
public sealed record PaymobTransaction(string TransactionId, long? PaymobOrderId, string? MerchantOrderId, long AmountCents,
    string Currency, bool Success, bool Pending, bool IsVoided, bool IsRefunded);

/// <summary>
/// HMAC-SHA512 verification of Paymob transaction callbacks: the values of these fields, in this order,
/// concatenated with no separator, signed with the account's HMAC secret, hex encoded (sent as ?hmac=).
/// </summary>
public static class PaymobCallbacks
{
    private static readonly string[] Fields =
    [
        "amount_cents", "created_at", "currency", "error_occured", "has_parent_transaction", "id", "integration_id",
        "is_3d_secure", "is_auth", "is_capture", "is_refunded", "is_standalone_payment", "is_voided", "order.id", "owner",
        "pending", "source_data.pan", "source_data.sub_type", "source_data.type", "success"
    ];

    /// <summary>Concatenated string for the processed callback, where "obj" is the transaction object.</summary>
    public static string ConcatFromObject(JsonElement obj) => string.Concat(Fields.Select(f => Lookup(obj, f)));

    /// <summary>
    /// The signature fields that are absent from a redirect. Paymob always signs all of them, so a missing one is
    /// why a real payment can look like a forged callback; logging the names (never the values) tells the operator
    /// what the provider actually sent.
    /// </summary>
    public static IReadOnlyList<string> MissingFields(Func<string, string?> query) =>
        Fields.Where(f => string.IsNullOrEmpty(f == "order.id" ? (query("order") ?? query("order_id")) : query(f))).ToList();

    /// <summary>Concatenated string for the redirect: the same fields as flat query parameters ("order" for order.id).</summary>
    public static string ConcatFromQuery(Func<string, string?> query) => string.Concat(Fields.Select(f => f switch
    {
        "order.id" => query("order") ?? query("order_id") ?? "",
        _ => query(f) ?? ""
    }));

    public static string Sign(string concatenated, string secret)
    {
        var hash = HMACSHA512.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(concatenated));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public static bool Verify(string concatenated, string? receivedHmac, string secret)
    {
        if (string.IsNullOrWhiteSpace(receivedHmac) || string.IsNullOrEmpty(secret)) return false;
        var expected = Encoding.ASCII.GetBytes(Sign(concatenated, secret));
        var actual = Encoding.ASCII.GetBytes(receivedHmac.Trim().ToLowerInvariant());
        return CryptographicOperations.FixedTimeEquals(expected, actual);
    }

    public static PaymobTransaction ParseObject(JsonElement obj)
    {
        string S(string path) => Lookup(obj, path);
        return new PaymobTransaction(S("id"), ToLong(S("order.id")), NullIfEmpty(S("order.merchant_order_id")),
            ToLong(S("amount_cents")) ?? -1, S("currency"), IsTrue(S("success")), IsTrue(S("pending")),
            IsTrue(S("is_voided")), IsTrue(S("is_refunded")));
    }

    public static PaymobTransaction ParseQuery(Func<string, string?> q) =>
        new(q("id") ?? "", ToLong(q("order") ?? q("order_id")), NullIfEmpty(q("merchant_order_id")),
            ToLong(q("amount_cents")) ?? -1, q("currency") ?? "", IsTrue(q("success")), IsTrue(q("pending")),
            IsTrue(q("is_voided")), IsTrue(q("is_refunded")));

    private static string Lookup(JsonElement obj, string path)
    {
        var cur = obj;
        foreach (var part in path.Split('.'))
        {
            if (cur.ValueKind != JsonValueKind.Object || !cur.TryGetProperty(part, out var next)) return "";
            cur = next;
        }
        return PaymobClient.JsonText(cur);
    }

    private static bool IsTrue(string? v) => string.Equals(v, "true", StringComparison.OrdinalIgnoreCase);
    private static long? ToLong(string? v) => long.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var x) ? x : null;
    private static string? NullIfEmpty(string? v) => string.IsNullOrWhiteSpace(v) ? null : v;
}
