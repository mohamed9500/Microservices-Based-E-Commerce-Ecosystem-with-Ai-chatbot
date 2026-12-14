using Nexus.BuildingBlocks.Data;
using Nexus.BuildingBlocks.Messaging;
using Nexus.BuildingBlocks.Web;
using Nexus.Contracts.Events;
using Nexus.Payments;
using Nexus.Payments.Data;
using Nexus.Payments.Endpoints;
using Nexus.Payments.Messaging;
using Nexus.Payments.Providers;
using Nexus.Payments.Services;

var builder = WebApplication.CreateBuilder(args);
builder.AddNexusDefaults("Nexus Payment Service (card + cash on delivery)");
builder.Services.AddServiceDbContext<PaymentDb>(builder.Configuration);

// Which methods this deployment offers. Demo payments are development-only unless Payments:AllowMock says otherwise.
var policy = PaymentPolicy.From(builder.Configuration, builder.Environment.IsDevelopment());
builder.Services.AddSingleton(policy);

// Card payments fail fast: a missing exchange rate or a broken return URL is a startup error, not a failed order
// whose stock was already reserved.
var paymobOptions = builder.Configuration.GetSection("Payments:Paymob").Get<PaymobOptions>() ?? new PaymobOptions();
var storeCurrency = builder.Configuration["Payments:StoreCurrency"] is { Length: > 0 } c ? c : "USD";
PaymobConfigValidator.ValidateOrThrow(paymobOptions, storeCurrency);

// The mock provider handles mock_success / mock_decline (demo without any account).
var providerName = builder.Configuration["Payments:Provider"] ?? "mock";
if (!string.Equals(providerName, "mock", StringComparison.OrdinalIgnoreCase))
    throw new InvalidOperationException($"Payments:Provider '{providerName}' is not implemented. Keep 'mock'; card payments use Payments:Paymob.");
builder.Services.AddSingleton<IPaymentProvider, MockPaymentProvider>();

// Paymob hosted card checkout (paymob_card). Offered only when its keys are configured.
builder.Services.Configure<PaymobOptions>(builder.Configuration.GetSection("Payments:Paymob"));
builder.Services.AddHttpClient<IPaymobClient, PaymobClient>(c => c.Timeout = TimeSpan.FromSeconds(20));
builder.Services.AddScoped<PaymobCheckoutService>();
// Always running: an order that is waiting for a card payment must not hold stock forever, even if the Paymob keys
// were removed after it was placed.
builder.Services.AddHostedService<PaymobExpiryService>();

builder.Services.AddScoped<PaymentHandlers>();
builder.Services.AddMessaging<PaymentDb>(builder.Configuration, "payments.q", r => r
    .On<InventoryReserved>((sp, e, ct) => sp.GetRequiredService<PaymentHandlers>().OnInventoryReservedAsync(e, ct))
    .On<OrderCancelled>((sp, e, ct) => sp.GetRequiredService<PaymentHandlers>().OnOrderCancelledAsync(e, ct)));

var app = builder.Build();
app.UseNexusDefaults();
app.MapPaymentEndpoints();
if (paymobOptions.Enabled)
    app.Logger.LogWarning(
        "Paymob card payments ENABLED ({Mode} mode, {Currency}, pay window {Minutes} min). The HMAC secret must match the Paymob dashboard, or every callback is rejected.",
        paymobOptions.TestMode ? "TEST" : "LIVE", paymobOptions.Currency, (int)paymobOptions.PayWindow.TotalMinutes);
else
    app.Logger.LogWarning("Paymob is not configured: card payments are not offered.");
if (policy.AllowMock)
    app.Logger.LogWarning("DEMO payments are enabled (Payments:AllowMock). Orders can be confirmed without real money: never leave this on for a live store.");
else
    app.Logger.LogInformation("Demo payments are disabled: the store offers card and cash on delivery only.");
await app.InitializeDatabaseAsync<PaymentDb>(PaymentSchemaUpgrade.ApplyAsync);
app.Run();

namespace Nexus.Payments
{
    /// <summary>Entry-point marker used by WebApplicationFactory in integration tests.</summary>
    public sealed class PaymentsApiMarker { }
}
