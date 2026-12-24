using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Validation;

namespace Zapper.Payments.Application.Models.Payments;

/// <summary>A payment requested by the app. There is no currency: every payment is ZAR.</summary>
/// <param name="Amount">Minor units (cents), at most R1,000,000.</param>
[ValidatableType]
public sealed record SubmitPaymentRequest(
    [Required, StringLength(64), RegularExpression("^[A-Za-z0-9_-]+$")] string AppPaymentId,
    [Required, StringLength(50), RegularExpression("^[A-Za-z0-9_-]+$")] string CustomerId,
    [Required, StringLength(15), RegularExpression("^[A-Za-z0-9]+$")] string SubMerchantId,
    [Range(typeof(long), "1", "100000000")] long Amount);
