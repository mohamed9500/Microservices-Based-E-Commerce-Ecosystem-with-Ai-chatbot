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
builder.AddNexusDefaults("Nexus Payment Service (mock + Paymob)");
builder.Services.AddServiceDbContext<PaymentDb>(builder.Configuration);

// The mock provider handles mock_success / mock_decline (demo without any account).
var providerName = builder.Configuration["Payments:Provider"] ?? "mock";
if (!string.Equals(providerName, "mock", StringComparison.OrdinalIgnoreCase))
    throw new InvalidOperationException($"Payments:Provider '{providerName}' is not implemented. Keep 'mock'; card payments use Payments:Paymob.");
builder.Services.AddSingleton<IPaymentProvider, MockPaymentProvider>();

// Paymob hosted card checkout (paymob_card). Offered only when its keys are configured.
builder.Services.Configure<PaymobOptions>(builder.Configuration.GetSection("Payments:Paymob"));
builder.Services.AddHttpClient<IPaymobClient, PaymobClient>(c => c.Timeout = TimeSpan.FromSeconds(20));
builder.Services.AddScoped<PaymobCheckoutService>();
builder.Services.AddHostedService<PaymobExpiryService>();

builder.Services.AddScoped<PaymentHandlers>();
builder.Services.AddMessaging<PaymentDb>(builder.Configuration, "payments.q", r => r
    .On<InventoryReserved>((sp, e, ct) => sp.GetRequiredService<PaymentHandlers>().OnInventoryReservedAsync(e, ct))
    .On<OrderCancelled>((sp, e, ct) => sp.GetRequiredService<PaymentHandlers>().OnOrderCancelledAsync(e, ct)));

var app = builder.Build();
app.UseNexusDefaults();
app.MapPaymentEndpoints();
var paymob = builder.Configuration.GetSection("Payments:Paymob").Get<PaymobOptions>() ?? new PaymobOptions();
if (paymob.Enabled)
    app.Logger.LogWarning("Paymob card payments ENABLED ({Mode} mode, {Currency}). Mock methods stay available.", paymob.TestMode ? "TEST" : "LIVE", paymob.Currency);
else
    app.Logger.LogWarning("Paymob is not configured: only MOCK payments are available. No real charges are made.");
await app.InitializeDatabaseAsync<PaymentDb>(PaymentSchemaUpgrade.ApplyAsync);
app.Run();

namespace Nexus.Payments
{
    /// <summary>Entry-point marker used by WebApplicationFactory in integration tests.</summary>
    public sealed class PaymentsApiMarker { }
}
