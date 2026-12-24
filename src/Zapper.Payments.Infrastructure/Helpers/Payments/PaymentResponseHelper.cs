using Zapper.Payments.Application.Enums.Payments;
using Zapper.Payments.Application.Models.Payments;
using Zapper.Payments.Domain.Entities;
using Zapper.Payments.Domain.Enums;

namespace Zapper.Payments.Infrastructure.Helpers.Payments;

/// <summary>The app's view of a stored payment. Response codes and attention flags stay internal.</summary>
public static class PaymentResponseHelper
{
    private const string FailedMessage = "We could not process that payment. Please try again.";

    public static PaymentStatusView ToStatusView(PaymentStatus status) => status switch
    {
        PaymentStatus.Pending or PaymentStatus.Submitted or PaymentStatus.Unknown => PaymentStatusView.Processing,
        PaymentStatus.Approved => PaymentStatusView.Approved,
        PaymentStatus.Declined => PaymentStatusView.Declined,
        PaymentStatus.Failed => PaymentStatusView.Failed,
        PaymentStatus.Reversed => PaymentStatusView.Reversed,
        PaymentStatus.PartiallyRefunded => PaymentStatusView.PartiallyRefunded,
        PaymentStatus.Refunded => PaymentStatusView.Refunded,
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
    };

    public static PaymentResponse ToResponse(Payment payment)
    {
        ArgumentNullException.ThrowIfNull(payment);

        var message = payment.Status == PaymentStatus.Failed && string.IsNullOrEmpty(payment.ClientMessage)
            ? FailedMessage
            : payment.ClientMessage;

        return new PaymentResponse(
            payment.AppPaymentId,
            payment.OrderNumber,
            ToStatusView(payment.Status),
            payment.Amount,
            payment.AuthorisedAmount,
            payment.RefundedAmount,
            payment.CurrencyCode,
            message,
            payment.Retryable,
            payment.CreatedAt,
            payment.UpdatedAt);
    }
}
