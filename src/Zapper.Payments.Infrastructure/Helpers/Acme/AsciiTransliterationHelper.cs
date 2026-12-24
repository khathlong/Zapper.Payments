using System.Text;

namespace Zapper.Payments.Infrastructure.Helpers.Acme;

/// <summary>
/// Upper-case printable ASCII from an explicit map: with InvariantGlobalization, <c>string.Normalize</c>
/// returns its input unchanged. The asterisk is removed, so only the facilitator's can appear.
/// </summary>
public static class AsciiTransliterationHelper
{
    private static readonly Dictionary<char, string> Map = BuildMap(
        ("ÀÁÂÃÄÅĀĄ", "A"), ("Æ", "AE"), ("ÇĆČ", "C"), ("ÐĎ", "D"), ("ÈÉÊËĒĘĚ", "E"), ("Ğ", "G"),
        ("ÌÍÎÏĪ", "I"), ("ŁĽ", "L"), ("ÑŃŇ", "N"), ("ÒÓÔÕÖØŌ", "O"), ("Œ", "OE"), ("ŔŘ", "R"),
        ("ŚŠŞ", "S"), ("ßẞ", "SS"), ("ŤŢ", "T"), ("Þ", "TH"), ("ÙÚÛÜŪŮ", "U"), ("ÝŸ", "Y"), ("ŹŻŽ", "Z"));

    public static string Transliterate(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        var result = new StringBuilder(value.Length);
        foreach (var character in value.ToUpperInvariant())
        {
            if (Map.TryGetValue(character, out var replacement))
            {
                result.Append(replacement);
                continue;
            }

            var next = character is > ' ' and <= '~' and not '*' ? character : ' ';
            if (next != ' ' || (result.Length > 0 && result[^1] != ' '))
            {
                result.Append(next);
            }
        }

        return result.ToString().TrimEnd();
    }

    private static Dictionary<char, string> BuildMap(params (string From, string To)[] rows) =>
        rows.SelectMany(row => row.From, (row, character) => (character, row.To))
            .ToDictionary(x => x.character, x => x.To);
}
