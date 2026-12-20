namespace Zapper.Payments.Infrastructure.Acme;

/// <summary>
/// CardAcceptorName is a fixed, space-padded, 40-character field read by position:
/// 1-23 merchant name, 24-36 city (13), 37-38 first two characters of the region, 39-40 country.
/// ASCII only. On ABSA, FNB and Nedbank positions 1-23 are "Facilitator*SubMerchant" and the asterisk
/// may appear only at position 4, 8 or 13; on Standard Bank they carry the sub-merchant name alone.
/// </summary>
public sealed class CardAcceptorNameFormatter(IAcquirerNameFormat acquirerFormat)
{
    public const int Length = 40;

    public string Format(string facilitatorName, string tradingName, string city, string region, string country) =>
        throw new NotImplementedException($"Implemented with its spec, using {acquirerFormat.GetType().Name}.");
}
