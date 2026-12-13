using Nexus.Contracts;

namespace Nexus.Payments.Providers;

/// <summary>Which payment methods this deployment offers.</summary>
public sealed record PaymentPolicy(bool AllowMock)
{
    /// <summary>Config key that overrides the default: Payments:AllowMock (PAYMENTS_ALLOW_MOCK).</summary>
    public const string ConfigKey = "Payments:AllowMock";

    /// <summary>
    /// Demo (mock) payments are development-only: they are offered when Payments:AllowMock is true, and otherwise
    /// only in the Development environment. A live store must never confirm an order without real money, so an
    /// unset value outside Development means "off".
    /// </summary>
    public static PaymentPolicy From(IConfiguration config, bool development)
    {
        var raw = config[ConfigKey];
        if (!string.IsNullOrWhiteSpace(raw))
            return new PaymentPolicy(bool.TryParse(raw.Trim(), out var v) && v);
        return new PaymentPolicy(development);
    }

    public static PaymentPolicy AllowAll { get; } = new(true);
    public static PaymentPolicy NoMock { get; } = new(false);

    /// <summary>Why a simulated method was refused, or null when it may be used.</summary>
    public string? Refuse(string paymentMethod) =>
        AllowMock || !PaymentMethods.IsMock(paymentMethod) ? null
            : "Demo payments are switched off on this store. Pay by card or choose cash on delivery.";
}
