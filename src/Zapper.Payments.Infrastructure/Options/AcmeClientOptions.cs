using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Configuration;
using Zapper.Payments.Infrastructure.Helpers.Acme;

namespace Zapper.Payments.Infrastructure.Options;

public sealed class AcmeClientOptions : IValidatableObject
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

    /// <summary>The asterisk follows the facilitator name and may only sit at position 4, 8 or 13.</summary>
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (FacilitatorName.Length is not (3 or 7 or 12)
            || !string.Equals(
                AsciiTransliterationHelper.Transliterate(FacilitatorName), FacilitatorName, StringComparison.OrdinalIgnoreCase))
        {
            yield return new ValidationResult(
                "FACILITATOR_NAME must be 3, 7 or 12 plain ASCII characters, without an asterisk.",
                [nameof(FacilitatorName)]);
        }
    }
}
