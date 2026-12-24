using System.Globalization;
using System.Text.Json;
using Acme.Stub.Contracts.Payments;

namespace Acme.Stub.Helpers;

public static class AcmeWireHelper
{
    /// <summary>A field the appendix does not have, to prove that clients ignore unknown fields.</summary>
    public const string StubVersion = "2";

    public static JsonSerializerOptions PascalCase { get; } = new() { PropertyNamingPolicy = null };

    public static JsonSerializerOptions CamelCase { get; } = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    /// <summary>SAST (fixed +02:00), no offset, millisecond precision.</summary>
    public static string Timestamp(DateTimeOffset utc) =>
        utc.ToOffset(TimeSpan.FromHours(2)).ToString("yyyy-MM-dd'T'HH:mm:ss.fff", CultureInfo.InvariantCulture);

    public static IResult Reply(PaymentResponse response, DateTimeOffset now, int statusCode = StatusCodes.Status200OK) =>
        Results.Json(
            new PaymentEnvelopeResponse(
                new MessageHeader(Timestamp(now), Guid.NewGuid().ToString(), "App"), response, StubVersion),
            PascalCase,
            statusCode: statusCode);

    public static IResult Error(
        int statusCode,
        string code,
        string description,
        DateTimeOffset now,
        string? transactionId = null,
        string? orderNumber = null) =>
        Reply(
            new PaymentResponse(
                transactionId, null, orderNumber, null, null, null, "Failure",
                new ResponseDetail("Application", code, description, "We could not process that payment."), null),
            now,
            statusCode);
}
