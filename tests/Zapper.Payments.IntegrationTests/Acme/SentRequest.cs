namespace Zapper.Payments.IntegrationTests.Acme;

internal sealed record SentRequest(HttpMethod Method, Uri Url, string? Authorization, string? Body, long Timestamp);
