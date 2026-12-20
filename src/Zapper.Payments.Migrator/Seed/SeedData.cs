using Microsoft.EntityFrameworkCore;
using Zapper.Payments.Application.Persistence;
using Zapper.Payments.Domain.Entities;

namespace Zapper.Payments.Migrator.Seed;

/// <summary>Demo data. Stub card tokens select the Acme scenario (see src/Acme.Stub/README.md).</summary>
public static class SeedData
{
    private static readonly (string Id, string TradingName, string City, string Region, string Mcc)[] SubMerchants =
    [
        ("ZAP0004182", "Cafe del Sol", "Cape Town", "WC", "5812"),
        // Accented name: exercises ASCII transliteration.
        ("ZAP0004183", "Café Señora Rosa", "Stellenbosch", "WC", "5814"),
        // Name over 23 characters and city over 13: exercises truncation.
        ("ZAP0004184", "The Extraordinarily Long Biltong Company", "Pietermaritzburg", "KZN", "5499"),
    ];

    private static readonly (string Id, string CustomerId, string Token, string Email)[] Cards =
    [
        ("01900000-0000-7000-8000-000000000001", "CUST-APPROVE", "tok_approve", "alice@example.com"),
        ("01900000-0000-7000-8000-000000000002", "CUST-DECLINE", "tok_decline_51", "bongani@example.com"),
        ("01900000-0000-7000-8000-000000000003", "CUST-DUPLICATE", "tok_duplicate_advice", "chen@example.com"),
        ("01900000-0000-7000-8000-000000000004", "CUST-OUTOFORDER", "tok_out_of_order", "dineo@example.com"),
    ];

    /// <summary>Inserts whatever is missing and returns the number of rows added.</summary>
    public static async Task<int> ApplyAsync(PaymentsDbContext db, TimeProvider timeProvider, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(timeProvider);

        var now = timeProvider.GetUtcNow();
        var existingMerchants = await db.SubMerchants.Select(x => x.Id).ToListAsync(cancellationToken);
        var existingCustomers = await db.StoredCards.Where(x => x.IsActive).Select(x => x.CustomerId).ToListAsync(cancellationToken);

        db.SubMerchants.AddRange(SubMerchants
            .Where(m => !existingMerchants.Contains(m.Id))
            .Select(m => new SubMerchant
            {
                Id = m.Id,
                TradingName = m.TradingName,
                City = m.City,
                Region = m.Region,
                Country = "ZA",
                MerchantCategoryCode = m.Mcc,
                CreatedAt = now,
            }));

        db.StoredCards.AddRange(Cards
            .Where(c => !existingCustomers.Contains(c.CustomerId))
            .Select(c => new StoredCard
            {
                Id = Guid.Parse(c.Id),
                CustomerId = c.CustomerId,
                Token = c.Token,
                Email = c.Email,
                IsActive = true,
                CreatedAt = now,
            }));

        return await db.SaveChangesAsync(cancellationToken);
    }
}
