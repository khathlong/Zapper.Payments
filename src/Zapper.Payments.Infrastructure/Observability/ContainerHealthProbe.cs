namespace Zapper.Payments.Infrastructure.Observability;

/// <summary>Backs "--health-check": the runtime images have no curl or wget.</summary>
public static class ContainerHealthProbe
{
    public const string HeartbeatPath = "/tmp/worker.heartbeat";

    private static readonly TimeSpan HttpTimeout = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan HeartbeatMaxAge = TimeSpan.FromSeconds(30);

    public static async Task<int> CheckHttpAsync(string url = "http://localhost:8080/health/ready")
    {
        try
        {
            using var client = new HttpClient { Timeout = HttpTimeout };
            using var response = await client.GetAsync(new Uri(url));
            return response.StatusCode == System.Net.HttpStatusCode.OK ? 0 : 1;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            return 1;
        }
    }

    public static int CheckHeartbeat()
    {
        var file = new FileInfo(HeartbeatPath);
        return file.Exists && TimeProvider.System.GetUtcNow().UtcDateTime - file.LastWriteTimeUtc < HeartbeatMaxAge
            ? 0
            : 1;
    }
}
