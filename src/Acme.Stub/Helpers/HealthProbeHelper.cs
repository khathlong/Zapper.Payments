namespace Acme.Stub.Helpers;

/// <summary>Backs "--health-check". A deliberate copy: the stub shares no code with the service.</summary>
public static class HealthProbeHelper
{
    public static async Task<int> CheckAsync()
    {
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
            using var response = await client.GetAsync(new Uri("http://localhost:8080/health"));
            return response.StatusCode == System.Net.HttpStatusCode.OK ? 0 : 1;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            return 1;
        }
    }
}
