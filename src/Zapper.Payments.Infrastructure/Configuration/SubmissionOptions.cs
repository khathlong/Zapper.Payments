using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Configuration;

namespace Zapper.Payments.Infrastructure.Configuration;

public sealed class SubmissionOptions
{
    [ConfigurationKeyName("PAYMENT_SUBMISSION_EXPIRY_SECONDS")]
    [Range(1, 3600, ErrorMessage = "PAYMENT_SUBMISSION_EXPIRY_SECONDS must be between 1 and 3600.")]
    public int ExpirySeconds { get; set; } = 60;
}
