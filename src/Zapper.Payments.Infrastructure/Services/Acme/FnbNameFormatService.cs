using Zapper.Payments.Infrastructure.Helpers.Acme;
using Zapper.Payments.Infrastructure.Interfaces.Acme;

namespace Zapper.Payments.Infrastructure.Services.Acme;

/// <summary>FNB: "Facilitator*SubMerchant" with the asterisk at position 4, 8 or 13 (ZAP puts it at 4).</summary>
public sealed class FnbNameFormatService : IAcquirerNameFormatService
{
    private const int Width = 23;

    public string FormatMerchantName(string facilitatorName, string tradingName)
    {
        var name = AsciiTransliterationHelper.Transliterate(facilitatorName) + "*"
            + AsciiTransliterationHelper.Transliterate(tradingName);
        return name.Length > Width ? name[..Width] : name.PadRight(Width);
    }
}
