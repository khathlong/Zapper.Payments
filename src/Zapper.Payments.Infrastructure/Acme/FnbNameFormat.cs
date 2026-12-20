namespace Zapper.Payments.Infrastructure.Acme;

/// <summary>FNB: "Facilitator*SubMerchant" with the asterisk at position 4, 8 or 13 (ZAP puts it at 4).</summary>
public sealed class FnbNameFormat : IAcquirerNameFormat
{
    public string FormatMerchantName(string facilitatorName, string tradingName) =>
        throw new NotImplementedException("Implemented with the CardAcceptorName spec.");
}
