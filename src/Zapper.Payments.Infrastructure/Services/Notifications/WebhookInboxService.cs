using System.Security.Cryptography;
using System.Text;
using System.Text.Unicode;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Zapper.Payments.Application.Enums.Notifications;
using Zapper.Payments.Application.Exceptions.Notifications;
using Zapper.Payments.Application.Interfaces.Notifications;
using Zapper.Payments.Domain.Enums;
using Zapper.Payments.Infrastructure.Helpers.Acme;
using Zapper.Payments.Infrastructure.Observability;
using Zapper.Payments.Infrastructure.Persistence;

namespace Zapper.Payments.Infrastructure.Services.Notifications;

/// <summary>Stores each notification once. What it says is read later, by the Worker.</summary>
internal sealed partial class WebhookInboxService(
    PaymentsDbContext db,
    TimeProvider timeProvider,
    ILogger<WebhookInboxService> logger) : IWebhookInboxService
{
    public async Task<InboxReceipt> StoreAsync(
        WebhookSource source,
        ReadOnlyMemory<byte> rawBody,
        string? traceParent,
        CancellationToken cancellationToken)
    {
        using var activity = Telemetry.ActivitySource.StartActivity("webhooks.receive");
        var inboxSource = source switch
        {
            WebhookSource.PaymentAdvice => InboxSource.PaymentAdvice,
            WebhookSource.TransactionStatus => InboxSource.TransactionStatus,
            _ => throw new ArgumentOutOfRangeException(nameof(source)),
        };

        var encoding = "utf8";
        string body;
        string? key;
        string? parkedReason = null;

        // Postgres text holds neither a NUL nor broken UTF-8.
        if (!Utf8.IsValid(rawBody.Span) || rawBody.Span.Contains((byte)0))
        {
            encoding = "base64";
            body = Convert.ToBase64String(rawBody.Span);
            parkedReason = "unreadable-body";
            key = $"unreadable:{Hash(rawBody.Span)}";
        }
        else
        {
            body = Encoding.UTF8.GetString(rawBody.Span);
            key = AcmeNotificationKeyHelper.Read(inboxSource, rawBody);
            if (key is null)
            {
                parkedReason = "unparseable";
                key = $"unparseable:{Hash(rawBody.Span)}";
            }
        }

        var now = timeProvider.GetUtcNow();
        var status = parkedReason is null ? InboxStatus.Pending : InboxStatus.Parked;
        int inserted;
        try
        {
            inserted = await db.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO inbox_messages
                    (id, source, dedupe_key, raw_body, body_encoding, received_at, status, available_at,
                     not_found_attempts, failure_count, parked_reason, trace_parent)
                VALUES
                    ({Guid.CreateVersion7()}, {inboxSource.ToString()}, {key}, {body}, {encoding}, {now},
                     {status.ToString()}, {now}, 0, 0, {parkedReason}, {traceParent})
                ON CONFLICT (source, dedupe_key) DO NOTHING
                """,
                cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new WebhookInboxUnavailableException("The notification could not be stored.", exception);
        }

        var receipt = inserted == 0 ? InboxReceipt.Duplicate
            : parkedReason is null ? InboxReceipt.Stored
            : InboxReceipt.Parked;

        activity?.SetTag("webhook.source", inboxSource.ToString());
        activity?.SetTag("webhook.result", receipt.ToString());
        Telemetry.WebhooksReceived.Add(
            1,
            new KeyValuePair<string, object?>("source", inboxSource.ToString()),
            new KeyValuePair<string, object?>("result", receipt.ToString()));
        if (receipt == InboxReceipt.Parked)
        {
            LogParked(logger, inboxSource, parkedReason!);
        }

        return receipt;
    }

    private static string Hash(ReadOnlySpan<byte> body) => Convert.ToHexStringLower(SHA256.HashData(body));

    [LoggerMessage(LogLevel.Warning, "Parked a {Source} notification on receipt: {Reason}")]
    private static partial void LogParked(ILogger logger, InboxSource source, string reason);
}
