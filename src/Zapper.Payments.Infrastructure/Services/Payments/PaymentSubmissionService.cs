using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using Zapper.Payments.Application.Exceptions.Payments;
using Zapper.Payments.Application.Interfaces.Payments;
using Zapper.Payments.Application.Models.Payments;
using Zapper.Payments.Domain.Entities;
using Zapper.Payments.Domain.Enums;
using Zapper.Payments.Domain.Helpers.Payments;
using Zapper.Payments.Infrastructure.Constants;
using Zapper.Payments.Infrastructure.Helpers.Payments;
using Zapper.Payments.Infrastructure.Helpers.Persistence;
using Zapper.Payments.Infrastructure.Interfaces.Payments;
using Zapper.Payments.Infrastructure.Observability;
using Zapper.Payments.Infrastructure.Options;
using Zapper.Payments.Infrastructure.Persistence;

namespace Zapper.Payments.Infrastructure.Services.Payments;

/// <summary>Records a payment and its outbox row in one transaction. Sending it is the Worker's job.</summary>
internal sealed partial class PaymentSubmissionService(
    PaymentsDbContext db,
    IPaymentProjectionUpdaterService projectionUpdater,
    TimeProvider timeProvider,
    IOptions<SubmissionOptions> options,
    ILogger<PaymentSubmissionService> logger) : IPaymentSubmissionService
{
    private const string AppPaymentIdIndex = "ix_payments_app_payment_id";

    private static readonly Func<ILogger, string, IDisposable?> AppPaymentScope =
        LoggerMessage.DefineScope<string>("AppPaymentId: {AppPaymentId}");

    private static readonly Func<ILogger, string, string, IDisposable?> TransactionScope =
        LoggerMessage.DefineScope<string, string>("TransactionId: {TransactionId}, OrderNumber: {OrderNumber}");

    public async Task<SubmissionResult> SubmitAsync(
        SubmitPaymentRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        using var activity = Telemetry.ActivitySource.StartActivity("payments.submit");
        activity?.SetTag("payment.app_id", request.AppPaymentId);
        using var scope = AppPaymentScope(logger, request.AppPaymentId);

        var hash = RequestHashHelper.Compute(request.CustomerId, request.SubMerchantId, request.Amount);

        if (await FindAsync(request.AppPaymentId, cancellationToken) is { } existing)
        {
            return Replay(existing, hash, activity);
        }

        var subMerchantExists = await db.SubMerchants
            .AnyAsync(m => m.Id == request.SubMerchantId, cancellationToken);
        var cardId = await db.StoredCards
            .Where(c => c.CustomerId == request.CustomerId && c.IsActive)
            .Select(c => (Guid?)c.Id)
            .SingleOrDefaultAsync(cancellationToken);

        if (cardId is null)
        {
            Count("rejected");
            throw new UnknownCustomerException();
        }

        if (!subMerchantExists)
        {
            Count("rejected");
            throw new UnknownSubMerchantException();
        }

        Payment payment;

        try
        {
            payment = await ConcurrencyRetryHelper.ExecuteAsync(
                db,
                ct => CreateAsync(request, hash, cardId.Value, ct),
                cancellationToken);
        }
        catch (DbUpdateException exception) when (IsDuplicate(exception))
        {
            // A concurrent request with this ID committed first; its payment is the one that counts.
            db.ChangeTracker.Clear();
            var winner = await FindAsync(request.AppPaymentId, cancellationToken)
                ?? throw new InvalidOperationException("The duplicated payment could not be read.", exception);
            return Replay(winner, hash, activity);
        }

        activity?.SetTag("payment.idempotent_replay", false);
        Count("accepted");
        using var created = BeginPaymentScope(payment);
        LogAccepted(logger);
        return new SubmissionResult(PaymentResponseHelper.ToResponse(payment), IsReplay: false);
    }

    private async Task<Payment> CreateAsync(
        SubmitPaymentRequest request,
        string hash,
        Guid cardId,
        CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var payment = new Payment
        {
            Id = Guid.CreateVersion7(),
            AppPaymentId = request.AppPaymentId,
            RequestHash = hash,
            CustomerId = request.CustomerId,
            SubMerchantId = request.SubMerchantId,
            StoredCardId = cardId,
            Amount = request.Amount,
            CurrencyCode = PaymentConstants.CurrencyCode,
            // Stored now and reused on every resend.
            TransactionId = Guid.CreateVersion7().ToString(),
            OrderNumber = await db.NextOrderNumberAsync(cancellationToken),
            ExpiresAt = now.AddSeconds(options.Value.ExpirySeconds),
            CreatedAt = now,
        };

        db.Payments.Add(payment);
        db.OutboxMessages.Add(new OutboxMessage
        {
            Id = Guid.CreateVersion7(),
            PaymentId = payment.Id,
            Type = OutboxMessageType.SubmitPayment,
            Payload = JsonSerializer.Serialize(new { paymentId = payment.Id }),
            TraceParent = Activity.Current?.Id,
            CreatedAt = now,
            AvailableAt = now,
            ExpiresAt = payment.ExpiresAt,
        });

        await projectionUpdater.ApplyAsync(
            payment,
            [
                new PaymentEvent
                {
                    EventType = PaymentEventType.Created,
                    Source = PaymentEventSource.System,
                    SourceEventKey = EventKeyHelper.Created(),
                    OccurredAt = now,
                },
            ],
            cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return payment;
    }

    private Task<Payment?> FindAsync(string appPaymentId, CancellationToken cancellationToken) =>
        db.Payments.AsNoTracking().SingleOrDefaultAsync(p => p.AppPaymentId == appPaymentId, cancellationToken);

    private SubmissionResult Replay(Payment payment, string hash, Activity? activity)
    {
        using var scope = BeginPaymentScope(payment);

        if (payment.RequestHash != hash)
        {
            Count("conflict");
            throw new DuplicatePaymentConflictException();
        }

        activity?.SetTag("payment.idempotent_replay", true);
        Count("replayed");
        LogReplayed(logger);
        return new SubmissionResult(PaymentResponseHelper.ToResponse(payment), IsReplay: true);
    }

    private IDisposable? BeginPaymentScope(Payment payment) =>
        TransactionScope(logger, payment.TransactionId, payment.OrderNumber);

    private static void Count(string result) =>
        Telemetry.PaymentsSubmitted.Add(1, new KeyValuePair<string, object?>("result", result));

    private static bool IsDuplicate(DbUpdateException exception) =>
        exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: AppPaymentIdIndex,
        };

    [LoggerMessage(LogLevel.Information, "Payment accepted")]
    private static partial void LogAccepted(ILogger logger);

    [LoggerMessage(LogLevel.Information, "Payment already submitted; returning it")]
    private static partial void LogReplayed(ILogger logger);
}
