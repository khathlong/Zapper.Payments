using Zapper.Payments.Infrastructure.Helpers.Acme;
using Zapper.Payments.Infrastructure.Interfaces.Acme;

namespace Zapper.Payments.Infrastructure.Services.Acme;

/// <summary>
/// CardAcceptorName is a fixed, space-padded, 40-character field read by position:
/// 1-23 merchant name, 24-36 city (13), 37-38 first two characters of the region, 39-40 country.
/// ASCII only. On ABSA, FNB and Nedbank positions 1-23 are "Facilitator*SubMerchant" and the asterisk
/// may appear only at position 4, 8 or 13; on Standard Bank they carry the sub-merchant name alone.
/// </summary>
public sealed class CardAcceptorNameFormatterService(IAcquirerNameFormatService acquirerFormat) : ICardAcceptorNameFormatterService
{
    public string Format(string facilitatorName, string tradingName, string city, string region, string country) =>
        acquirerFormat.FormatMerchantName(facilitatorName, tradingName)
        + Field(city, 13)
        + Field(region, 2)
        + Field(country, 2);

    private static string Field(string value, int width)
    {
        var text = AsciiTransliterationHelper.Transliterate(value);
        return text.Length > width ? text[..width] : text.PadRight(width);
    }
}
