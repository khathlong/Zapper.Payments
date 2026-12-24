using System.Globalization;
using System.Net;
using System.Text.Json;
using Zapper.Payments.Domain.Enums;
using Zapper.Payments.Domain.Outcomes;
using Zapper.Payments.Infrastructure.Models.Acme.Contracts;

namespace Zapper.Payments.Infrastructure.Helpers.Acme;

/// <summary>Spec 02 §7, top to bottom. Anything not recognised is Unknown, never Declined.</summary>
public static class AcmeResponseHelper
{
    public static GatewayOutcome Map(
        AcmeOperation operation,
        HttpStatusCode status,
        string body,
        TimeSpan? retryAfter,
        long requestedAmount)
    {
        var response = Read(body)?.PaymentResponse;
        var detail = response?.ResponseDetail;
        var query = operation == AcmeOperation.QueryTransaction;

        return status switch
        {
            HttpStatusCode.OK => MapOk(query, response, requestedAmount),
            HttpStatusCode.NotFound when query => new NotFound(),
            HttpStatusCode.Conflict when !query && detail?.Code == "E09"
                && !string.IsNullOrEmpty(response!.TransactionID) => new ReferenceInUse(response.TransactionID),
            HttpStatusCode.TooManyRequests => new NotSent(retryAfter ?? TimeSpan.FromSeconds(1)),
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden =>
                new Misconfigured(detail?.Code ?? ((int)status).ToString(CultureInfo.InvariantCulture)),
            HttpStatusCode.BadRequest => new Rejected(detail?.Code ?? "400", detail?.Description),
            _ => new Unknown($"http-{(int)status}"),
        };
    }

    /// <summary>An earlier attempt may have charged, so only a query can tell (DEC-18).</summary>
    public static GatewayOutcome AfterPossibleSend(GatewayOutcome outcome) =>
        outcome.Value is NotSent or Misconfigured or Rejected ? new Unknown("possible-earlier-attempt") : outcome;

    /// <summary>The envelope, or null when the body is not one.</summary>
    public static AcmePaymentResponse? Read(string body)
    {
        try
        {
            return JsonSerializer.Deserialize<AcmePaymentResponse>(body, AcmeJsonHelper.PascalCase);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static GatewayOutcome MapOk(bool query, PaymentResponse? response, long requestedAmount)
    {
        if (response?.ResponseDetail?.Code is not { Length: > 0 } code)
        {
            return new Unknown("unreadable-response");
        }

        var detail = response.ResponseDetail;
        var transactionAt = SastClockHelper.Parse(response.TransactionDateTime);

        if (response.TransactionStatus == "Processing")
        {
            return query ? new Pending() : new Unknown("processing");
        }

        if (code == "00")
        {
            return new Approved(
                code,
                Truncate(detail.Source, 50),
                Truncate(detail.ClientMessage, 100),
                Truncate(response.AuthCode, 6),
                response.AuthAmount ?? requestedAmount,
                Truncate(response.ReconID, 50),
                transactionAt);
        }

        return response.TransactionStatus is "Success" or "Failure" or "Complete"
            ? new Declined(
                Truncate(code, 3)!,
                Truncate(detail.Source, 50),
                detail.Description,
                Truncate(detail.ClientMessage, 100),
                transactionAt)
            : new Unknown("unrecognised-status");
    }

    private static string? Truncate(string? value, int length) =>
        string.IsNullOrEmpty(value) ? null : value.Length > length ? value[..length] : value;
}
