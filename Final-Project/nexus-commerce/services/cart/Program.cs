using Microsoft.EntityFrameworkCore;
using Nexus.BuildingBlocks.Data;
using Nexus.BuildingBlocks.Messaging;
using Nexus.BuildingBlocks.Web;
using Nexus.Cart;
using Nexus.Cart.Clients;
using Nexus.Cart.Data;
using Nexus.Cart.Endpoints;
using Nexus.Cart.Messaging;
using Nexus.Contracts.Events;

var builder = WebApplication.CreateBuilder(args);
builder.AddNexusDefaults("Nexus Cart Service");
builder.Services.AddServiceDbContext<CartDb>(builder.Configuration);
builder.Services.AddServiceClient<ICatalogClient, CatalogClient>(builder.Configuration, "Catalog");
builder.Services.AddServiceClient<IInventoryClient, InventoryClient>(builder.Configuration, "Inventory");

// The cart is emptied when the order is confirmed, not when it is placed (idempotent via the inbox): a card payment
// that fails or expires keeps the basket so the customer can try again.
builder.Services.AddScoped<CartCleanup>();
builder.Services.AddMessaging<CartDb>(builder.Configuration, "cart.q", r => r
    .On<OrderConfirmed>((sp, e, ct) => sp.GetRequiredService<CartCleanup>().OnOrderConfirmedAsync(e, ct)));

var app = builder.Build();
app.UseNexusDefaults();
app.MapCartEndpoints();
await app.InitializeDatabaseAsync<CartDb>();
app.Run();

namespace Nexus.Cart
{
    /// <summary>Entry-point marker used by WebApplicationFactory in integration tests.</summary>
    public sealed class CartApiMarker { }
}
