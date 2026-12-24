using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Polly;
using Polly.CircuitBreaker;
using Polly.RateLimiting;
using Polly.Timeout;
using Zapper.Payments.Application.Interfaces.Acme;
using Zapper.Payments.Domain.Entities;
using Zapper.Payments.Domain.Enums;
using Zapper.Payments.Domain.Outcomes;
using Zapper.Payments.Infrastructure.Constants;
using Zapper.Payments.Infrastructure.Exceptions.Acme;
using Zapper.Payments.Infrastructure.Helpers.Acme;
using Zapper.Payments.Infrastructure.Helpers.Payments;
using Zapper.Payments.Infrastructure.Interfaces.Acme;
using Zapper.Payments.Infrastructure.Models.Acme;
using Zapper.Payments.Infrastructure.Observability;
using Zapper.Payments.Infrastructure.Options;

namespace Zapper.Payments.Infrastructure.Services.Acme;

/// <summary>Typed client. The base address, bearer token and resilience pipeline are set at registration.</summary>
public sealed partial class AcmeClientService(
    HttpClient httpClient,
    IAcmePaymentRequestBuilderService requestBuilder,
    IAcmeInteractionRecorderService recorder,
    IOptions<AcmeClientOptions> options,
    TimeProvider timeProvider,
    ILogger<AcmeClientService> logger) : IAcmeClientService
{
    public async Task<GatewayOutcome> SubmitPaymentAsync(
        Payment payment,
        StoredCard card,
        SubMerchant subMerchant,
        CancellationToken cancellationToken)
    {
        var envelope = requestBuilder.Build(payment, card, subMerchant);
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/payment")
        {
            Content = new StringContent(
                JsonSerializer.Serialize(envelope, AcmeJsonHelper.PascalCase), Encoding.UTF8, "application/json"),
        };

        var interaction = NewInteraction(payment, AcmeOperation.SubmitPayment);
        interaction.OurMessageId = envelope.MessageHeader.MessageID;
        interaction.RequestBody = JsonSerializer.Serialize(AcmeBodyRedactionHelper.Redact(envelope), AcmeJsonHelper.PascalCase);

        return await CallAsync(payment, request, interaction, payment.ExpiresAt, cancellationToken);
    }

    public async Task<GatewayOutcome> QueryTransactionAsync(Payment payment, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(payment);

        var path = $"apirttq/query/Merchant/{Uri.EscapeDataString(options.Value.MerchantId)}"
            + $"?TransactionID={Uri.EscapeDataString(payment.TransactionId)}";
        using var request = new HttpRequestMessage(HttpMethod.Get, path);

        return await CallAsync(
            payment, request, NewInteraction(payment, AcmeOperation.QueryTransaction), null, cancellationToken);
    }

    private static string Describe(Exception exception) => $"{exception.GetType().Name}: {exception.Message}";

    [LoggerMessage(Message = "Acme {Operation} ended {Outcome} (HTTP {HttpStatus}, code {ResponseCode}) after {DurationMs} ms: {Detail}")]
    private static partial void LogOutcome(
        ILogger logger,
        LogLevel level,
        string operation,
        string outcome,
        int? httpStatus,
        string? responseCode,
        long? durationMs,
        string? detail);

    private AcmeInteraction NewInteraction(Payment payment, AcmeOperation operation) => new()
    {
        Id = Guid.CreateVersion7(),
        PaymentId = payment.Id,
        Direction = InteractionDirection.Outbound,
        Operation = operation,
        OccurredAt = timeProvider.GetUtcNow(),
    };

    private async Task<GatewayOutcome> CallAsync(
        Payment payment,
        HttpRequestMessage request,
        AcmeInteraction interaction,
        DateTimeOffset? deadline,
        CancellationToken cancellationToken)
    {
        var operation = interaction.Operation == AcmeOperation.SubmitPayment ? "submit_payment" : "query_transaction";
        using var scope = logger.BeginPaymentScope(payment);
        using var activity = Telemetry.ActivitySource.StartActivity($"acme.{operation}", ActivityKind.Client);
        activity?.SetTag("acme.transaction_id", payment.TransactionId);
        activity?.SetTag("acme.order_number", payment.OrderNumber);

        var state = new AcmeCallState { Deadline = deadline };
        var context = ResilienceContextPool.Shared.Get(cancellationToken);
        context.Properties.Set(AcmeCallState.Key, state);
        request.SetResilienceContext(context);

        var started = timeProvider.GetTimestamp();
        string? responseCode = null;
        GatewayOutcome outcome = new Unknown("cancelled");
        try
        {
            if (timeProvider.GetUtcNow() >= deadline)
            {
                throw new AcmeDeadlinePassedException();
            }

            using var response = await httpClient.SendAsync(request, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            interaction.HttpStatus = (int)response.StatusCode;
            interaction.ResponseBody = body;

            var envelope = AcmeResponseHelper.Read(body);
            interaction.AcmeMessageId = envelope?.MessageHeader?.MessageID;
            responseCode = envelope?.PaymentResponse?.ResponseDetail?.Code;
            outcome = AcmeResponseHelper.Map(
                interaction.Operation, response.StatusCode, body, RetryAfter(response), payment.Amount);
        }
        catch (AcmeDeadlinePassedException exception)
        {
            interaction.Error = Describe(exception);
            outcome = state.Attempted ? new Unknown("expired-during-retry") : new NotSent(TimeSpan.Zero);
        }
        catch (Exception exception) when (exception is RateLimiterRejectedException or BrokenCircuitException)
        {
            interaction.Error = Describe(exception);
            if (exception is RateLimiterRejectedException)
            {
                Telemetry.AcmeRateLimited.Add(1, new KeyValuePair<string, object?>("source", "local_limiter"));
            }

            outcome = new NotSent(AcmeConstants.LocalRetryAfter);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested
            && exception is HttpRequestException or IOException or TimeoutRejectedException or OperationCanceledException)
        {
            interaction.Error = Describe(exception);
            outcome = !state.Attempted || AcmeTransportFailureHelper.NeverConnected(exception)
                ? new NotSent(AcmeConstants.LocalRetryAfter)
                : new Unknown("timeout");
        }
        catch (Exception exception)
        {
            interaction.Error = Describe(exception);
            throw;
        }
        finally
        {
            if (state.MightHaveReached)
            {
                outcome = AcmeResponseHelper.AfterPossibleSend(outcome);
            }

            var elapsed = timeProvider.GetElapsedTime(started);
            interaction.DurationMs = (long)elapsed.TotalMilliseconds;
            Observe(activity, operation, outcome, interaction, responseCode, elapsed);
            await recorder.RecordAsync(interaction);
            ResilienceContextPool.Shared.Return(context);
        }

        return outcome;
    }

    private void Observe(
        Activity? activity,
        string operation,
        GatewayOutcome outcome,
        AcmeInteraction interaction,
        string? responseCode,
        TimeSpan elapsed)
    {
        var name = outcome.Value!.GetType().Name;
        var operationTag = new KeyValuePair<string, object?>("operation", operation);
        activity?.SetTag("acme.response_code", responseCode);
        activity?.SetTag("acme.outcome", name);
        Telemetry.AcmeRequestDuration.Record(
            elapsed.TotalSeconds, operationTag, new KeyValuePair<string, object?>("outcome", name));
        Telemetry.AcmeResponses.Add(
            1,
            operationTag,
            new KeyValuePair<string, object?>("http_status", interaction.HttpStatus),
            new KeyValuePair<string, object?>("code", responseCode));

        var level = outcome.Value switch
        {
            Misconfigured => LogLevel.Error,
            NotSent or Unknown => LogLevel.Warning,
            _ => LogLevel.Information,
        };
        var detail = outcome.Value.ToString();
        LogOutcome(
            logger, level, operation, name, interaction.HttpStatus, responseCode, interaction.DurationMs, detail);
    }

    private TimeSpan? RetryAfter(HttpResponseMessage response) =>
        response.Headers.RetryAfter is { } header ? header.Delta ?? header.Date - timeProvider.GetUtcNow() : null;
}
