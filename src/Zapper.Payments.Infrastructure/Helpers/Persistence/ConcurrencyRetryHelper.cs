using Microsoft.EntityFrameworkCore;
using Npgsql;
using Zapper.Payments.Application.Exceptions.Common;
using Zapper.Payments.Infrastructure.Constants;

namespace Zapper.Payments.Infrastructure.Helpers.Persistence;

/// <summary>The one way to write to a payment (spec 05 §7).</summary>
internal static class ConcurrencyRetryHelper
{
    private const string EventKeyIndex = "ix_payment_events_payment_id_source_event_key";

    public static Task ExecuteAsync(
        DbContext context,
        Func<CancellationToken, Task> operation,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(operation);

        return ExecuteAsync(
            context,
            async ct =>
            {
                await operation(ct);
                return true;
            },
            cancellationToken);
    }

    /// <summary>
    /// Runs <paramref name="operation"/>, which must load, apply and save, in one transaction. If another writer
    /// got there first, everything is rolled back and the whole operation runs again, so it must not call
    /// anything outside the database. The last conflict is reported as <see cref="ConcurrencyConflictException"/>.
    /// </summary>
    public static Task<T> ExecuteAsync<T>(
        DbContext context,
        Func<CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(operation);

        // The execution strategy re-runs transient failures, as EnableRetryOnFailure requires.
        return context.Database.CreateExecutionStrategy().ExecuteAsync(
            async strategyToken =>
            {
                for (var attempt = 1; ; attempt++)
                {
                    context.ChangeTracker.Clear();
                    await using var transaction = await context.Database.BeginTransactionAsync(strategyToken);

                    try
                    {
                        var result = await operation(strategyToken);
                        await transaction.CommitAsync(strategyToken);
                        return result;
                    }
                    catch (DbUpdateException exception) when (IsConflict(exception))
                    {
                        await transaction.RollbackAsync(strategyToken);

                        if (attempt >= ConcurrencyConstants.MaxAttempts)
                        {
                            throw new ConcurrencyConflictException("The record was changed concurrently.", exception);
                        }
                    }
                }
            },
            cancellationToken);
    }

    // An xmin conflict, or another writer adding the same event first. Other unique violations are real errors.
    private static bool IsConflict(DbUpdateException exception) =>
        exception is DbUpdateConcurrencyException
        || exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: EventKeyIndex,
        };
}
