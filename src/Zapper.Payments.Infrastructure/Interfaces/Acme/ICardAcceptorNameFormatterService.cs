namespace Zapper.Payments.Infrastructure.Interfaces.Acme;

public interface ICardAcceptorNameFormatterService
{
    string Format(string facilitatorName, string tradingName, string city, string region, string country);
}
