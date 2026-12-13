namespace Nexus.Contracts;

/// <summary>Deterministic ids so independent service databases can seed consistent development data.</summary>
public static class SeedIds
{
    public static Guid Product(int n) => new($"00000000-0000-4000-8000-{n:D12}");
    public static Guid Category(int n) => new($"00000000-0000-4000-9000-{n:D12}");
    public static Guid User(int n) => new($"00000000-0000-4000-a000-{n:D12}");
}

public static class PaymentMethods
{
    public const string MockSuccess = "mock_success";
    public const string MockDecline = "mock_decline";
    /// <summary>Real card payment on Paymob's hosted checkout page (test mode or live, depending on the keys).</summary>
    public const string PaymobCard = "paymob_card";
    /// <summary>Cash on delivery: nothing is charged online, the courier collects the total when the order arrives.</summary>
    public const string CashOnDelivery = "cash_on_delivery";
    public static readonly string[] All = [MockSuccess, MockDecline, PaymobCard, CashOnDelivery];
    /// <summary>Methods where the customer pays on the provider's own page (the payment completes later, via callback).</summary>
    public static bool IsHosted(string method) => method == PaymobCard;
    /// <summary>Methods paid offline, outside the store (the order is confirmed without an online payment).</summary>
    public static bool IsCashOnDelivery(string? method) => method == CashOnDelivery;
    /// <summary>Simulated methods that never touch a payment network. Development only: the store must hide them.</summary>
    public static bool IsMock(string? method) => method is MockSuccess or MockDecline;
}
