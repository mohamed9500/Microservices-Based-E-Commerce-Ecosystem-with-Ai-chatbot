using Microsoft.EntityFrameworkCore;

namespace Nexus.Orders.Data;

/// <summary>
/// The project uses EnsureCreated (no EF migrations), which never changes a table that already exists.
/// This adds the checkout/collection columns to an Orders table created by an older version, so existing Docker
/// volumes keep working. Every statement is idempotent; it does nothing on a fresh database.
/// </summary>
public static class OrderSchemaUpgrade
{
    private static readonly string[] Statements =
    [
        "IF COL_LENGTH('Orders', 'ChargedAmount') IS NULL ALTER TABLE [Orders] ADD [ChargedAmount] decimal(18,2) NULL;",
        "IF COL_LENGTH('Orders', 'ChargedCurrency') IS NULL ALTER TABLE [Orders] ADD [ChargedCurrency] nvarchar(3) NULL;",
        "IF COL_LENGTH('Orders', 'CodPhoneConfirmedUtc') IS NULL ALTER TABLE [Orders] ADD [CodPhoneConfirmedUtc] datetime2 NULL;",
        "IF COL_LENGTH('Orders', 'MoneyCollectedAtUtc') IS NULL ALTER TABLE [Orders] ADD [MoneyCollectedAtUtc] datetime2 NULL;"
    ];

    public static async Task ApplyAsync(OrderDb db, IServiceProvider _)
    {
        if (!db.Database.IsRelational()) return; // EF InMemory (tests)
        foreach (var sql in Statements) await db.Database.ExecuteSqlRawAsync(sql);
    }
}
