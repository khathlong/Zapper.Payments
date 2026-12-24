using Zapper.Payments.Worker.Constants;

namespace Zapper.Payments.Worker.Helpers;

/// <summary>The Worker has no HTTP server, so a recently touched file is its health signal.</summary>
public static class WorkerHeartbeatHelper
{
    private static readonly TimeSpan MaxAge = TimeSpan.FromSeconds(30);

    /// <summary>Backs "--health-check": returns the process exit code.</summary>
    public static int Check()
    {
        var file = new FileInfo(HeartbeatConstants.Path);
        return file.Exists && TimeProvider.System.GetUtcNow().UtcDateTime - file.LastWriteTimeUtc < MaxAge ? 0 : 1;
    }
}
