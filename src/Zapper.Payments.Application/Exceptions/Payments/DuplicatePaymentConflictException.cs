namespace Zapper.Payments.Application.Exceptions.Payments;

/// <summary>The app payment ID was already used for a different request.</summary>
public sealed class DuplicatePaymentConflictException : Exception
{
    public DuplicatePaymentConflictException()
        : this("The app payment ID was already used for a different request.")
    {
    }

    public DuplicatePaymentConflictException(string message)
        : base(message)
    {
    }

    public DuplicatePaymentConflictException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
