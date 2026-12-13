using Microsoft.EntityFrameworkCore;

namespace Nexus.Payments.Data;

/// <summary>
/// The project uses EnsureCreated (no EF migrations), which never changes a table that already exists.
/// This adds the checkout columns to a Payments table created by an older version, so existing
/// Docker volumes keep working. Every statement is idempotent; it does nothing on a fresh database.
/// </summary>
public static class PaymentSchemaUpgrade
{
    private static readonly string[] Statements =
    [
        "IF COL_LENGTH('Payments', 'PaymentMethod') IS NULL ALTER TABLE [Payments] ADD [PaymentMethod] nvarchar(30) NULL;",
        "IF COL_LENGTH('Payments', 'ProviderOrderId') IS NULL ALTER TABLE [Payments] ADD [ProviderOrderId] bigint NULL;",
        "IF COL_LENGTH('Payments', 'ProviderTransactionId') IS NULL ALTER TABLE [Payments] ADD [ProviderTransactionId] nvarchar(50) NULL;",
        "IF COL_LENGTH('Payments', 'DuplicateTransactionId') IS NULL ALTER TABLE [Payments] ADD [DuplicateTransactionId] nvarchar(50) NULL;",
        "IF COL_LENGTH('Payments', 'ChargedAmountCents') IS NULL ALTER TABLE [Payments] ADD [ChargedAmountCents] bigint NULL;",
        "IF COL_LENGTH('Payments', 'ChargedCurrency') IS NULL ALTER TABLE [Payments] ADD [ChargedCurrency] nvarchar(3) NULL;",
        "IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Payments_ProviderOrderId' AND object_id = OBJECT_ID('Payments')) CREATE INDEX [IX_Payments_ProviderOrderId] ON [Payments] ([ProviderOrderId]);",
        "IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Payments_Status_CreatedAtUtc' AND object_id = OBJECT_ID('Payments')) CREATE INDEX [IX_Payments_Status_CreatedAtUtc] ON [Payments] ([Status], [CreatedAtUtc]);"
    ];

    public static async Task ApplyAsync(PaymentDb db, IServiceProvider _)
    {
        if (!db.Database.IsRelational()) return; // EF InMemory (tests)
        foreach (var sql in Statements) await db.Database.ExecuteSqlRawAsync(sql);
    }
}
