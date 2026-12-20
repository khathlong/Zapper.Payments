using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.RateLimiting;
using Acme.Stub.Contracts;

namespace Acme.Stub.Scenarios;

public static class AcmeEndpoints
{
    private static readonly TimeSpan HangDuration = TimeSpan.FromSeconds(35);

    public static void MapAcmeEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/payment", SubmitAsync);
        app.MapGet("/apirttq/query/Merchant/{merchantId}", Query);
    }

    private static async Task<IResult> SubmitAsync(
        HttpContext context,
        StubSettings settings,
        TransactionStore store,
        WebhookSender webhooks,
        RateLimiter limiter,
        TimeProvider timeProvider,
        IHostApplicationLifetime lifetime)
    {
        var now = timeProvider.GetUtcNow();
        if (Refuse(context, settings, limiter, now) is { } refusal)
        {
            return refusal;
        }

        PaymentRequest? payment;
        try
        {
            var envelope = await context.Request.ReadFromJsonAsync<PaymentEnvelopeRequest>(AcmeWire.PascalCase);
            payment = envelope?.MessageHeader?.MessageID is null ? null : envelope.PaymentRequest;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            payment = null;
        }

        if (payment is null || !IsValid(payment, settings))
        {
            return AcmeWire.Error(400, "E01", "Body invalid or required field missing", now);
        }

        var suffix = payment.Amount!.Value % 1000;
        if (suffix == 429 && store.IsFirstAttempt(payment.TransactionID!))
        {
            return TooManyRequests(context, now);
        }

        if (suffix == 503)
        {
            return AcmeWire.Error(503, "E50", "The gateway is degraded", now, payment.TransactionID, payment.OrderNumber);
        }

        var hangs = suffix == 999;
        var candidate = new Transaction(payment, Decide(payment, now), now, hangs ? now + HangDuration : now);
        var (transaction, added) = store.GetOrAdd(candidate, now);

        if (!added)
        {
            return transaction.Request.TransactionID == payment.TransactionID
                ? AcmeWire.Reply(transaction.Outcome, now)
                : AcmeWire.Error(
                    409, "E09", "Retrieval Reference Number already in use", now,
                    transaction.Request.TransactionID, payment.OrderNumber);
        }

        if (hangs)
        {
            // No Advice for this scenario, so only the transaction query can resolve it.
            await Task.Delay(HangDuration, timeProvider, lifetime.ApplicationStopping);
        }
        else
        {
            _ = NotifyAsync(transaction, settings, webhooks, timeProvider, lifetime.ApplicationStopping);
        }

        return AcmeWire.Reply(transaction.Outcome, timeProvider.GetUtcNow());
    }

    private static IResult Query(
        string merchantId,
        HttpContext context,
        StubSettings settings,
        TransactionStore store,
        RateLimiter limiter,
        TimeProvider timeProvider)
    {
        var now = timeProvider.GetUtcNow();
        if (Refuse(context, settings, limiter, now) is { } refusal)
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

        var outcome = now < transaction.ResolvesAt
            ? transaction.Outcome with { TransactionStatus = "Processing", AuthCode = "", AuthAmount = null }
            : transaction.Outcome;

        return AcmeWire.Reply(outcome, now);
    }

    private static IResult? Refuse(HttpContext context, StubSettings settings, RateLimiter limiter, DateTimeOffset now)
    {
        var presented = Encoding.UTF8.GetBytes(context.Request.Headers.Authorization.ToString());
        if (!CryptographicOperations.FixedTimeEquals(presented, Encoding.UTF8.GetBytes($"Bearer {settings.ApiKey}")))
        {
            return AcmeWire.Error(401, "E02", "API key missing or not valid", now);
        }

        using var lease = limiter.AttemptAcquire();
        return lease.IsAcquired ? null : TooManyRequests(context, now);
    }

    private static IResult TooManyRequests(HttpContext context, DateTimeOffset now)
    {
        context.Response.Headers.RetryAfter = "1";
        return AcmeWire.Error(429, "E29", "Rate limit exceeded", now);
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

    private static PaymentResponse Decide(PaymentRequest payment, DateTimeOffset now)
    {
        var token = payment.Card!.Token;
        var (code, description, message) = token switch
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
            AcmeWire.Timestamp(now),
            payment.OrderNumber,
            $"MR{RandomNumberGenerator.GetInt32(100_000_000, 1_000_000_000)}",
            TransactionStore.Rrn(payment.OrderNumber!),
            approved ? RandomNumberGenerator.GetInt32(100_000, 1_000_000).ToString(CultureInfo.InvariantCulture) : "",
            "Success",
            new ResponseDetail("Acquirer", code, description, message),
            approved ? token == "tok_partial_auth" ? amount / 2 : amount : null);
    }

    private static async Task NotifyAsync(
        Transaction transaction,
        StubSettings settings,
        WebhookSender webhooks,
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
            "REST");

        try
        {
            if (token == "tok_out_of_order")
            {
                await Task.Delay(settings.OutOfOrderDelay, timeProvider, cancellationToken);
            }

            var deliveries = token == "tok_duplicate_advice" ? 3 : 1;
            for (var i = 0; i < deliveries; i++)
            {
                await webhooks.SendAdviceAsync(advice, cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The stub is stopping.
        }
    }
}
