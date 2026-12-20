using System.ComponentModel.DataAnnotations;

namespace Zapper.Payments.Api.Contracts;

public sealed record SubmitPaymentRequest(
    [Required, StringLength(64)] string AppPaymentId,
    [Required, StringLength(50)] string CustomerId,
    [Required, StringLength(15)] string SubMerchantId,
    [Range(typeof(long), "1", "9223372036854775807")] long Amount,
    [StringLength(3, MinimumLength = 3)] string? CurrencyCode);
