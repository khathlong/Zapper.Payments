using Microsoft.EntityFrameworkCore;

namespace Zapper.Payments.Application.Common;

public static class ConcurrencyRetry
{
    public const int MaxAttempts = 3;

    /// <summary>
    /// Runs <paramref name="operation"/>, which must load, apply and save. On a concurrency conflict the
    /// change tracker is cleared and the operation runs again. The last conflict propagates (HTTP 409).
    /// </summary>
    public static async Task<T> ExecuteAsync<T>(
        DbContext context,
        Func<CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(operation);

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await operation(cancellationToken);
            }
            catch (DbUpdateConcurrencyException) when (attempt < MaxAttempts)
            {
                context.ChangeTracker.Clear();
            }
        }
    }
}
