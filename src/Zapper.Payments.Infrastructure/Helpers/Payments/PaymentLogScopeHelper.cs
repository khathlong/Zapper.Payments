using Microsoft.Extensions.Logging;
using Zapper.Payments.Domain.Entities;

namespace Zapper.Payments.Infrastructure.Helpers.Payments;

/// <summary>Puts a payment's identifiers on every log line written while it is handled.</summary>
internal static class PaymentLogScopeHelper
{
    private static readonly Func<ILogger, string, string, string, IDisposable?> Scope =
        LoggerMessage.DefineScope<string, string, string>(
            "AppPaymentId:{AppPaymentId} TransactionId:{TransactionId} OrderNumber:{OrderNumber}");

    public static IDisposable? BeginPaymentScope(this ILogger logger, Payment payment) =>
        Scope(logger, payment.AppPaymentId, payment.TransactionId, payment.OrderNumber);
}
