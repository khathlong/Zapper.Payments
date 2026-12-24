using Zapper.Payments.Domain.Entities;

namespace Zapper.Payments.Infrastructure.Models.Payments;

/// <summary>An attempt that has been recorded and may now be sent.</summary>
/// <param name="FirstSentBefore">The row's first send before this attempt; set means Acme may already have it.</param>
internal sealed record ClaimedSubmission(
    Payment Payment,
    StoredCard Card,
    SubMerchant SubMerchant,
    int Attempt,
    int ClaimCount,
    DateTimeOffset? FirstSentBefore);
