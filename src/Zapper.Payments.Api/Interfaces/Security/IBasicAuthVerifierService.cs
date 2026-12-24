namespace Zapper.Payments.Api.Interfaces.Security;

public interface IBasicAuthVerifierService
{
    bool IsValid(string? authorizationHeader);
}
