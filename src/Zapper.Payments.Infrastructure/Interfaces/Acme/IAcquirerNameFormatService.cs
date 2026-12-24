namespace Zapper.Payments.Infrastructure.Interfaces.Acme;

public interface IAcquirerNameFormatService
{
    /// <summary>Builds positions 1-23 of CardAcceptorName.</summary>
    string FormatMerchantName(string facilitatorName, string tradingName);
}
