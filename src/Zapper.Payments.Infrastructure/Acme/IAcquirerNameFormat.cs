namespace Zapper.Payments.Infrastructure.Acme;

public interface IAcquirerNameFormat
{
    /// <summary>Builds positions 1-23 of CardAcceptorName.</summary>
    string FormatMerchantName(string facilitatorName, string tradingName);
}
