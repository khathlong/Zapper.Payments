namespace Zapper.Payments.Application.Exceptions.Payments;

/// <summary>The customer has no active card.</summary>
public sealed class UnknownCustomerException : Exception
{
    public UnknownCustomerException()
        : this("The customer has no active card.")
    {
    }

    public UnknownCustomerException(string message)
        : base(message)
    {
    }

    public UnknownCustomerException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
