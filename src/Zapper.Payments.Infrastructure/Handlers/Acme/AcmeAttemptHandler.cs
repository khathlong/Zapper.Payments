using System.Net;
using Microsoft.Extensions.Http.Resilience;
using Zapper.Payments.Infrastructure.Exceptions.Acme;
using Zapper.Payments.Infrastructure.Helpers.Acme;
using Zapper.Payments.Infrastructure.Models.Acme;
using Zapper.Payments.Infrastructure.Observability;

namespace Zapper.Payments.Infrastructure.Handlers.Acme;

/// <summary>Runs inside the resilience pipeline, so it sees every attempt after any wait for the rate limit.</summary>
internal sealed class AcmeAttemptHandler(TimeProvider timeProvider) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var state = request.GetResilienceContext()?.Properties.GetValue(AcmeCallState.Key, null!)
            ?? throw new InvalidOperationException("An Acme request was sent without its call state.");

        if (timeProvider.GetUtcNow() >= state.Deadline)
        {
            throw new AcmeDeadlinePassedException();
        }

        state.Attempted = true;
        HttpResponseMessage response;
        try
        {
            response = await base.SendAsync(request, cancellationToken);
            // Read the body here so that the attempt timeout covers it too.
            await response.Content.LoadIntoBufferAsync(cancellationToken);
        }
        catch (Exception exception)
        {
            state.MightHaveReached |= !AcmeTransportFailureHelper.NeverConnected(exception);
            throw;
        }

        state.MightHaveReached |=
            response.StatusCode == HttpStatusCode.RequestTimeout || (int)response.StatusCode >= 500;
        if (response.StatusCode == HttpStatusCode.TooManyRequests)
        {
            Telemetry.AcmeRateLimited.Add(1, new KeyValuePair<string, object?>("source", "acme_429"));
        }

        return response;
    }
}
