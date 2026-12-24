namespace Zapper.Payments.Application.Exceptions.Payments;

/// <summary>The sub-merchant does not exist.</summary>
public sealed class UnknownSubMerchantException : Exception
{
    public UnknownSubMerchantException()
        : this("The sub-merchant does not exist.")
    {
    }

    public UnknownSubMerchantException(string message)
        : base(message)
    {
    }

    public UnknownSubMerchantException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
