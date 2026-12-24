namespace Zapper.Payments.Application.Exceptions.Common;

/// <summary>A record was still being changed by someone else after every retry. Surfaces as HTTP 409.</summary>
public sealed class ConcurrencyConflictException : Exception
{
    public ConcurrencyConflictException()
        : this("The record was changed concurrently.")
    {
    }

    public ConcurrencyConflictException(string message)
        : base(message)
    {
    }

    public ConcurrencyConflictException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
