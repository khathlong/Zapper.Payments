namespace Zapper.Payments.Api.Helpers;

/// <summary>Backs "--health-check": the runtime images have no curl or wget.</summary>
public static class ApiHealthProbeHelper
{
    public static async Task<int> CheckAsync()
    {
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
            using var response = await client.GetAsync(new Uri("http://localhost:8080/health/ready"));
            return response.StatusCode == System.Net.HttpStatusCode.OK ? 0 : 1;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            return 1;
        }
    }
}
