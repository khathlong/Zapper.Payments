using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.RateLimiting;
using Acme.Stub.Contracts.Payments;
using Acme.Stub.Contracts.Webhooks;
using Acme.Stub.Helpers;
using Acme.Stub.Interfaces;
using Acme.Stub.Models;
using Acme.Stub.Options;
using Acme.Stub.Services;

namespace Acme.Stub.Endpoints;

public static class AcmeEndpoints
{
    private static readonly TimeSpan AdviceFirstHold = TimeSpan.FromSeconds(2);

    public static void MapAcmeEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/payment", SubmitAsync);
        app.MapGet("/apirttq/query/Merchant/{merchantId}", Query);
    }

    private static async Task<IResult> SubmitAsync(
        HttpContext context,
        StubSettings settings,
        ITransactionStoreService store,
        IWebhookSenderService webhooks,
        RateLimiter limiter,
        TimeProvider timeProvider,
        IHostApplicationLifetime lifetime)
    {
        var now = timeProvider.GetUtcNow();
        if (Unauthorised(context, settings, now) is { } unauthorised)
        {
            return unauthorised;
        }

        PaymentRequest? payment;
        try
        {
            var envelope = await context.Request.ReadFromJsonAsync<PaymentEnvelopeRequest>(AcmeWireHelper.PascalCase);
            payment = envelope?.MessageHeader?.MessageID is null ? null : envelope.PaymentRequest;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            payment = null;
        }

        // Counted before any refusal: every request for an ID is a submission.
        var call = payment?.TransactionID is { Length: > 0 } id ? store.CountSubmission(id) : 0;

        if (RateLimited(context, limiter, now) is { } limited)
        {
            return limited;
        }

        if (payment is null || !IsValid(payment, settings))
        {
            return AcmeWireHelper.Error(400, "E01", "Body invalid or required field missing", now);
        }

        // The last four digits of the amount set the transport behaviour; the token sets the outcome.
        var trigger = payment.Amount!.Value % 10_000;
        switch (trigger)
        {
            case 4290 when call == 1:
            case 4291 when call <= 4:
                return TooManyRequests(context, now);
            case 4292 when call == 1:
                return TooManyRequests(context, now, retryAfterSeconds: 30);
            case 5030:
                return AcmeWireHelper.Error(
                    503, "E50", "The gateway is degraded", now, payment.TransactionID, payment.OrderNumber);
            case 7778:
                // Never reaches the acquirer, so nothing is recorded.
                await Task.Delay(settings.HangDuration, timeProvider, lifetime.ApplicationStopping);
                return AcmeWireHelper.Error(
                    504, "E50", "The acquirer did not answer", timeProvider.GetUtcNow(),
                    payment.TransactionID, payment.OrderNumber);
        }

        // 7777 is always recorded as approved, and stays Processing while its response is held.
        var candidate = new Transaction(
            payment,
            Decide(payment, approve: trigger == 7777, now),
            now,
            trigger == 7777 ? now + settings.HangDuration : now);
        var (transaction, added) = store.GetOrAdd(candidate, now);

        if (!added)
        {
            return transaction.Request.TransactionID == payment.TransactionID
                ? AcmeWireHelper.Reply(CurrentOutcome(transaction, now), now)
                : AcmeWireHelper.Error(
                    409, "E09", "Retrieval Reference Number already in use", now,
                    transaction.Request.TransactionID, payment.OrderNumber);
        }

        var stopping = lifetime.ApplicationStopping;
        Task NotifyAfter(TimeSpan delay) =>
            NotifyAsync(transaction, delay, settings, store, webhooks, timeProvider, stopping);

        switch (trigger)
        {
            case 7777:
                // No Advice, so only the transaction query can resolve it.
                await Task.Delay(settings.HangDuration, timeProvider, stopping);
                break;
            case 7779:
                // The Advice goes out; the synchronous response is lost.
                _ = NotifyAfter(settings.AdviceDelay);
                await Task.Delay(settings.HangDuration, timeProvider, stopping);
                break;
            default:
                if (payment.Card!.Token == "tok_advice_first")
                {
                    await NotifyAfter(TimeSpan.Zero);
                    await Task.Delay(AdviceFirstHold, timeProvider, stopping);
                }
                else
                {
                    _ = NotifyAfter(settings.AdviceDelay);
                }

                break;
        }

        return AcmeWireHelper.Reply(transaction.Outcome, timeProvider.GetUtcNow());
    }

    private static IResult Query(
        string merchantId,
        HttpContext context,
        StubSettings settings,
        ITransactionStoreService store,
        RateLimiter limiter,
        TimeProvider timeProvider)
    {
        var now = timeProvider.GetUtcNow();
        if ((Unauthorised(context, settings, now) ?? RateLimited(context, limiter, now)) is { } refusal)
        {
            return refusal;
        }

        var transaction = string.Equals(merchantId, settings.MerchantId, StringComparison.OrdinalIgnoreCase)
            ? store.Find(context.Request.Query["TransactionID"], context.Request.Query["OrderNumber"])
            : null;

        if (transaction is null)
        {
            return Results.NotFound();
        }

        return AcmeWireHelper.Reply(CurrentOutcome(transaction, now), now);
    }

    private static PaymentResponse CurrentOutcome(Transaction transaction, DateTimeOffset now) =>
        now < transaction.ResolvesAt
            ? transaction.Outcome with { TransactionStatus = "Processing", AuthCode = "", AuthAmount = null }
            : transaction.Outcome;

    private static IResult? Unauthorised(HttpContext context, StubSettings settings, DateTimeOffset now)
    {
        var presented = Encoding.UTF8.GetBytes(context.Request.Headers.Authorization.ToString());
        return CryptographicOperations.FixedTimeEquals(presented, Encoding.UTF8.GetBytes($"Bearer {settings.ApiKey}"))
            ? null
            : AcmeWireHelper.Error(401, "E02", "API key missing or not valid", now);
    }

    private static IResult? RateLimited(HttpContext context, RateLimiter limiter, DateTimeOffset now)
    {
        using var lease = limiter.AttemptAcquire();
        return lease.IsAcquired ? null : TooManyRequests(context, now);
    }

    private static IResult TooManyRequests(HttpContext context, DateTimeOffset now, int retryAfterSeconds = 1)
    {
        context.Response.Headers.RetryAfter = retryAfterSeconds.ToString(CultureInfo.InvariantCulture);
        return AcmeWireHelper.Error(429, "E29", "Rate limit exceeded", now);
    }

    private static bool IsValid(PaymentRequest payment, StubSettings settings) =>
        string.Equals(payment.MerchantID, settings.MerchantId, StringComparison.OrdinalIgnoreCase)
        && payment.TransactionID is { Length: > 0 and <= 50 }
        && payment.OrderNumber is { Length: > 0 and <= 50 } orderNumber
        && orderNumber.All(char.IsAsciiLetterOrDigit)
        && payment.Amount is > 0
        && payment.PaymentService is { Length: > 0 }
        && payment.Card?.Token is { Length: > 0 }
        && payment.SubMerchantID is { Length: > 0 and <= 15 }
        && payment.MerchantCategoryCode is { Length: 4 }
        && payment.CardAcceptorName is { Length: 40 } name
        && name.IndexOf('*', StringComparison.Ordinal) is -1 or 3 or 7 or 12;

    private static PaymentResponse Decide(PaymentRequest payment, bool approve, DateTimeOffset now)
    {
        var token = payment.Card!.Token;
        var (code, description, message) = (approve ? null : token) switch
        {
            "tok_decline_51" => ("51", "Insufficient funds", "There was not enough money in the account."),
            "tok_decline_05" => ("05", "Do not honour", "Your bank declined this payment."),
            "tok_retryable_91" => ("91", "Issuer or switch inoperative", "The bank could not be reached. Please try again."),
            _ => ("00", "Approved or completed successfully", "Approved."),
        };
        var approved = code == "00";
        var amount = payment.Amount!.Value;

        return new PaymentResponse(
            payment.TransactionID,
            AcmeWireHelper.Timestamp(now),
            payment.OrderNumber,
            $"MR{RandomNumberGenerator.GetInt32(100_000_000, 1_000_000_000)}",
            RrnHelper.Rrn(payment.OrderNumber!),
            approved ? RandomNumberGenerator.GetInt32(100_000, 1_000_000).ToString(CultureInfo.InvariantCulture) : "",
            "Success",
            new ResponseDetail("Acquirer", code, description, message),
            approved ? token == "tok_partial_auth" ? amount / 2 : amount : null);
    }

    private static async Task NotifyAsync(
        Transaction transaction,
        TimeSpan delay,
        StubSettings settings,
        ITransactionStoreService store,
        IWebhookSenderService webhooks,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var request = transaction.Request;
        var outcome = transaction.Outcome;
        var token = request.Card!.Token;

        var advice = new PaymentAdviceRequest(
            "Payment",
            settings.MerchantId,
            request.TransactionID!,
            outcome.TransactionDateTime!,
            request.OrderNumber!,
            outcome.ReconID!,
            outcome.RetrievalReferenceNumber!,
            RandomNumberGenerator.GetInt32(1, 1_000_000).ToString(CultureInfo.InvariantCulture),
            request.Amount!.Value,
            request.CurrencyCode ?? "ZAR",
            request.PaymentService!,
            outcome.TransactionStatus,
            outcome.ResponseDetail.Source,
            outcome.ResponseDetail.Code,
            outcome.ResponseDetail.Description,
            outcome.AuthCode!,
            "541333******1429",
            "REST",
            AcmeWireHelper.StubVersion);

        try
        {
            await Task.Delay(delay, timeProvider, cancellationToken);

            var deliveries = token == "tok_duplicate_advice" ? 3 : 1;
            for (var i = 0; i < deliveries; i++)
            {
                await webhooks.SendAdviceAsync(
                    advice, () => store.CountAdviceDelivery(advice.TransactionID), cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The stub is stopping.
        }
    }
}
