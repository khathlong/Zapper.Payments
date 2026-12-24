namespace Zapper.Payments.IntegrationTests.Stub;

/// <summary>A notification exactly as it arrived.</summary>
internal sealed record ReceivedWebhook(string Path, string? Authorization, string? Signature, byte[] Body);
