namespace Acme.Stub.Options;

public sealed record StubSettings(
    string ApiKey,
    string MerchantId,
    string AdviceUsername,
    string AdvicePassword,
    string WebhookSecret,
    Uri AdviceUrl,
    Uri StatusUrl,
    TimeSpan HangDuration,
    TimeSpan AdviceDelay)
{
    public static StubSettings From(IConfiguration configuration)
    {
        string Required(string name) => configuration[name] is { Length: > 0 } value
            ? value
            : throw new InvalidOperationException($"Required environment variable '{name}' is not set.");

        return new StubSettings(
            Required("ACME_API_KEY"),
            Required("ACME_MERCHANT_ID"),
            Required("ACME_ADVICE_USERNAME"),
            Required("ACME_ADVICE_PASSWORD"),
            Required("ACME_WEBHOOK_SECRET"),
            new Uri(Required("ACME_STUB_ADVICE_URL")),
            new Uri(Required("ACME_STUB_STATUS_URL")),
            // Longer than the client's 35 s attempt timeout, so a hang always times out.
            TimeSpan.FromSeconds(configuration.GetValue("ACME_STUB_HANG_SECONDS", 45)),
            TimeSpan.FromMilliseconds(configuration.GetValue("ACME_STUB_ADVICE_DELAY_MS", 200)));
    }
}
