using Zapper.Payments.Infrastructure.Helpers.Acme;

namespace Zapper.Payments.UnitTests.Infrastructure;

[TestFixture]
public sealed class AcmeTransportFailureHelperTests
{
    [Test, Property("Req", "DEC-18")]
    public async Task NeverConnected_ConnectTimeout_IsTrue()
    {
        using var handler = new SocketsHttpHandler
        {
            ConnectTimeout = TimeSpan.FromMilliseconds(100),
            ConnectCallback = async (_, token) =>
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
                return Stream.Null;
            },
        };
        using var client = new HttpClient(handler);

        var exception = await CatchAsync(() => client.GetAsync(new Uri("http://acme.test")));

        Assert.That(AcmeTransportFailureHelper.NeverConnected(exception), Is.True);
    }

    [TestCase(HttpRequestError.NameResolutionError, true)]
    [TestCase(HttpRequestError.ConnectionError, true)]
    [TestCase(HttpRequestError.SecureConnectionError, true)]
    [TestCase(HttpRequestError.ResponseEnded, false)]
    [TestCase(HttpRequestError.Unknown, false)]
    [Property("Req", "DEC-18")]
    public void NeverConnected_RequestError_DependsOnWhenItFailed(HttpRequestError error, bool never) =>
        Assert.That(AcmeTransportFailureHelper.NeverConnected(new HttpRequestException(error)), Is.EqualTo(never));

    [Test, Property("Req", "DEC-18")]
    public void NeverConnected_PlainCancellation_IsFalse() =>
        Assert.That(AcmeTransportFailureHelper.NeverConnected(new TaskCanceledException()), Is.False);

    private static async Task<Exception> CatchAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception exception)
        {
            return exception;
        }

        throw new AssertionException("Expected the request to fail.");
    }
}
