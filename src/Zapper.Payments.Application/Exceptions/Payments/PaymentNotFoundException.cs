namespace Zapper.Payments.Application.Exceptions.Payments;

/// <summary>No payment has this app payment ID.</summary>
public sealed class PaymentNotFoundException : Exception
{
    public PaymentNotFoundException()
        : this("No payment has this app payment ID.")
    {
    }

    public PaymentNotFoundException(string message)
        : base(message)
    {
    }

    public PaymentNotFoundException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
