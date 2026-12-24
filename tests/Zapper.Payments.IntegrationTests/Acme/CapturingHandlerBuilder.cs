using Microsoft.Extensions.Http;

namespace Zapper.Payments.IntegrationTests.Acme;

/// <summary>Runs the registered handler configuration so a test can read the primary handler.</summary>
internal sealed class CapturingHandlerBuilder(IServiceProvider services) : HttpMessageHandlerBuilder
{
    public override string? Name { get; set; } = "IAcmeClientService";

    public override HttpMessageHandler PrimaryHandler { get; set; } = new HttpClientHandler();

    public override IList<DelegatingHandler> AdditionalHandlers { get; } = [];

    public override IServiceProvider Services => services;

    public override HttpMessageHandler Build() => PrimaryHandler;
}
