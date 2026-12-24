namespace Zapper.Payments.Api.Interfaces.Security;

public interface IHmacSignatureVerifierService
{
    bool IsValid(ReadOnlySpan<byte> body, string? signature);
}
