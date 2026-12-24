using Zapper.Payments.Domain.Entities;

namespace Zapper.Payments.Infrastructure.Models.Payments;

/// <summary>What a submission's outcome means for the payment and its outbox row.</summary>
/// <param name="Events">Facts to append.</param>
/// <param name="ReleaseAfter">Null marks the row processed; otherwise nothing reached Acme and it is sent again.</param>
public sealed record SubmissionHandling(IReadOnlyList<PaymentEvent> Events, TimeSpan? ReleaseAfter);
