namespace Zapper.Payments.Infrastructure.Helpers.Acme;

public static class AcmeTransportFailureHelper
{
    /// <summary>True when the connection never opened, so no byte of the request was written.</summary>
    public static bool NeverConnected(Exception exception) => exception switch
    {
        HttpRequestException request => request.HttpRequestError is HttpRequestError.NameResolutionError
            or HttpRequestError.ConnectionError
            or HttpRequestError.SecureConnectionError
            or HttpRequestError.ProxyTunnelError,
        // How SocketsHttpHandler reports its ConnectTimeout.
        OperationCanceledException { InnerException: TimeoutException } => true,
        _ => false,
    };
}
