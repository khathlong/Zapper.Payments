using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Configuration;

namespace Zapper.Payments.Infrastructure.Configuration;

public sealed class WebhookOptions
{
    [ConfigurationKeyName("ACME_MERCHANT_ID")]
    [Required(ErrorMessage = "ACME_MERCHANT_ID is required.")]
    public string MerchantId { get; set; } = string.Empty;

    [ConfigurationKeyName("ACME_ADVICE_USERNAME")]
    [Required(ErrorMessage = "ACME_ADVICE_USERNAME is required.")]
    public string AdviceUsername { get; set; } = string.Empty;

    [ConfigurationKeyName("ACME_ADVICE_PASSWORD")]
    [Required(ErrorMessage = "ACME_ADVICE_PASSWORD is required.")]
    public string AdvicePassword { get; set; } = string.Empty;

    [ConfigurationKeyName("ACME_ADVICE_PASSWORD_PREVIOUS")]
    public string? AdvicePasswordPrevious { get; set; }

    [ConfigurationKeyName("ACME_WEBHOOK_SECRET")]
    [Required(ErrorMessage = "ACME_WEBHOOK_SECRET is required.")]
    public string WebhookSecret { get; set; } = string.Empty;

    [ConfigurationKeyName("ACME_WEBHOOK_SECRET_PREVIOUS")]
    public string? WebhookSecretPrevious { get; set; }
}
