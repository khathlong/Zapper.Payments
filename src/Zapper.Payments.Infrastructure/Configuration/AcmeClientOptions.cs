using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Configuration;

namespace Zapper.Payments.Infrastructure.Configuration;

public sealed class AcmeClientOptions
{
    [ConfigurationKeyName("ACME_BASE_URL")]
    [Required(ErrorMessage = "ACME_BASE_URL is required.")]
    public Uri? BaseUrl { get; set; }

    [ConfigurationKeyName("ACME_API_KEY")]
    [Required(ErrorMessage = "ACME_API_KEY is required.")]
    public string ApiKey { get; set; } = string.Empty;

    [ConfigurationKeyName("ACME_MERCHANT_ID")]
    [Required(ErrorMessage = "ACME_MERCHANT_ID is required.")]
    public string MerchantId { get; set; } = string.Empty;

    [ConfigurationKeyName("ACME_REQUEST_TIMEOUT_SECONDS")]
    [Range(1, 300, ErrorMessage = "ACME_REQUEST_TIMEOUT_SECONDS must be between 1 and 300.")]
    public int RequestTimeoutSeconds { get; set; } = 35;

    [ConfigurationKeyName("ACME_MAX_REQUESTS_PER_SECOND")]
    [Range(1, 1000, ErrorMessage = "ACME_MAX_REQUESTS_PER_SECOND must be between 1 and 1000.")]
    public int MaxRequestsPerSecond { get; set; } = 20;

    [ConfigurationKeyName("FACILITATOR_NAME")]
    [Required(ErrorMessage = "FACILITATOR_NAME is required.")]
    public string FacilitatorName { get; set; } = string.Empty;

    [ConfigurationKeyName("ACQUIRER")]
    [Required(ErrorMessage = "ACQUIRER is required.")]
    [AllowedValues("FNB", ErrorMessage = "ACQUIRER must be FNB (the only supported format).")]
    public string Acquirer { get; set; } = string.Empty;
}
