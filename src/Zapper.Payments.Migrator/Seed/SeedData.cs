using Microsoft.EntityFrameworkCore;
using Zapper.Payments.Application.Models.Seeding;
using Zapper.Payments.Domain.Entities;
using Zapper.Payments.Domain.Enums;
using Zapper.Payments.Infrastructure.Persistence;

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

    // One customer per stub token, so every scenario can be triggered through the public API.
    private static readonly (string Id, string CustomerId, string Token, string Email)[] Cards =
    [
        ("01900000-0000-7000-8000-000000000011", "cust-approve", "tok_approve", "approve@example.com"),
        ("01900000-0000-7000-8000-000000000012", "cust-decline", "tok_decline_51", "decline@example.com"),
        ("01900000-0000-7000-8000-000000000013", "cust-do-not-honour", "tok_decline_05", "donothonour@example.com"),
        ("01900000-0000-7000-8000-000000000014", "cust-retryable", "tok_retryable_91", "retryable@example.com"),
        ("01900000-0000-7000-8000-000000000015", "cust-duplicate-advice", "tok_duplicate_advice", "duplicate@example.com"),
        ("01900000-0000-7000-8000-000000000016", "cust-partial", "tok_partial_auth", "partial@example.com"),
        ("01900000-0000-7000-8000-000000000017", "cust-advice-first", "tok_advice_first", "advicefirst@example.com"),
    ];

    /// <summary>Settled payments of 20 December 2026 (SAST), for the daily summary.</summary>
    public static IReadOnlyList<HistoricPaymentSeed> HistoricPayments { get; } =
    [
        new("seed-001", "cust-approve", "ZAP0004182", 1999, [Approved(At(9, 15), 1999)]),
        new("seed-002", "cust-decline", "ZAP0004182", 2500,
        [
            new(PaymentEventType.Declined, At(10, 2), ResponseCode: "51",
                ClientMessage: "There was not enough money in the account."),
        ]),
        new("seed-003", "cust-approve", "ZAP0004182", 5000,
        [
            Approved(At(12, 30), 5000),
            new(PaymentEventType.Refunded, At(16, 0), 1500),
        ]),
        new("seed-004", "cust-approve", "ZAP0004183", 2500,
        [
            Approved(At(13, 45), 2500),
            new(PaymentEventType.Reversed, At(13, 50), 2500),
        ]),
        // 21:30 UTC: still the 20th in SAST.
        new("seed-005", "cust-approve", "ZAP0004183", 3000, [Approved(At(23, 30), 3000)]),
        // Partially authorised: 1000 of the 2000 requested.
        new("seed-006", "cust-partial", "ZAP0004184", 2000, [Approved(At(11, 0), 1000)]),
    ];

    private static HistoricPaymentEventSeed Approved(DateTimeOffset at, long authorised) =>
        new(PaymentEventType.Approved, at, authorised, "00", "Approved.");

    private static DateTimeOffset At(int hour, int minute) =>
        new(2026, 12, 20, hour, minute, 0, TimeSpan.FromHours(2));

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
