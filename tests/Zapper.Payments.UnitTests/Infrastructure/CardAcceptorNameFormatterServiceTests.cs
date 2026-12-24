using Microsoft.Extensions.Options;
using Zapper.Payments.Infrastructure.Helpers.Acme;
using Zapper.Payments.Infrastructure.Options;
using Zapper.Payments.Infrastructure.Services.Acme;
using FsProperty = FsCheck.NUnit.PropertyAttribute;

namespace Zapper.Payments.UnitTests.Infrastructure;

// FsCheck supplies the arguments, which the NUnit analyser cannot see.
#pragma warning disable NUnit1027

[TestFixture]
public sealed class CardAcceptorNameFormatterServiceTests
{
    private static readonly CardAcceptorNameFormatterService Formatter = new(new FnbNameFormatService());

    [TestCase("Cafe del Sol", "Cape Town", "WC", "ZAP*CAFE DEL SOL       CAPE TOWN    WCZA")]
    [TestCase("Café Señora Rosa", "Johannesburg", "GP", "ZAP*CAFE SENORA ROSA   JOHANNESBURG GPZA")]
    [TestCase("The Very Long Trading Name Ltd", "Port Elizabeth Central", "EC", "ZAP*THE VERY LONG TRADIPORT ELIZABETECZA")]
    [TestCase("Straße*Bäckerei", "Knysna", "WC", "ZAP*STRASSE BACKEREI   KNYSNA       WCZA")]
    [Property("Req", "ACME-09")]
    public void Format_GoldenExample_IsExact(string tradingName, string city, string region, string expected) =>
        Assert.That(Formatter.Format("ZAP", tradingName, city, region, "ZA"), Is.EqualTo(expected));

    [FsProperty(MaxTest = 500), NUnit.Framework.Property("Req", "ACME-09")]
    public bool Format_AnyInput_IsFortyPrintableAsciiWithOneAsteriskInPlace(
        string? tradingName, string? city, string? region, string? country, int facilitatorIndex)
    {
        var facilitator = new[] { "ZAP", "ZAPPERS", "ZAPPERPAYMNT" }[(int)((uint)facilitatorIndex % 3)];

        var name = Formatter.Format(facilitator, tradingName ?? "", city ?? "", region ?? "", country ?? "");

        return name.Length == 40
            && name.All(c => c is >= ' ' and <= '~' && !char.IsAsciiLetterLower(c))
            && name.Count(c => c == '*') == 1
            && name.IndexOf('*', StringComparison.Ordinal) == facilitator.Length;
    }

    [TestCase("àÁÂÃÄÅĀĄ æ çćč ðď", "AAAAAAAA AE CCC DD")]
    [TestCase("èéêëēęě ğ ìíîïī łľ ñńň", "EEEEEEE G IIIII LL NNN")]
    [TestCase("òóôõöøō œ ŕř śšş ßẞ ťţ þ", "OOOOOOO OE RR SSS SSSS TT TH")]
    [TestCase("ùúûüūů ýÿ źżž", "UUUUUU YY ZZZ")]
    [TestCase("  a*b\t€c  ", "A B C")]
    [Property("Req", "ACME-09")]
    public void Transliterate_Characters_FollowTheExplicitMap(string input, string expected) =>
        Assert.That(AsciiTransliterationHelper.Transliterate(input), Is.EqualTo(expected));

    [TestCase("ZAP", true)]
    [TestCase("ZAPPERS", true)]
    [TestCase("ZAPPERPAYMNT", true)]
    [TestCase("ZAPP", false)]
    [TestCase("ZA*", false)]
    [TestCase("ZÁP", false)]
    [Property("Req", "ACME-09")]
    public void Options_FacilitatorName_MustPutTheAsteriskAt4Or8Or13(string facilitator, bool valid)
    {
        var options = new AcmeClientOptions
        {
            BaseUrl = new Uri("http://acme.test"),
            ApiKey = "k",
            MerchantId = "m",
            Acquirer = "FNB",
            FacilitatorName = facilitator,
        };

        var result = new DataAnnotationValidateOptions<AcmeClientOptions>(Options.DefaultName)
            .Validate(Options.DefaultName, options);

        Assert.That(result.Succeeded, Is.EqualTo(valid));
    }
}
