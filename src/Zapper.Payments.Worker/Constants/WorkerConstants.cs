namespace Zapper.Payments.Worker.Constants;

public static class WorkerConstants
{
    public const int DispatchBatchSize = 10;

    public const int ReconcileBatchSize = 5;

    public const int InboxBatchSize = 20;

    public static readonly TimeSpan DispatchInterval = TimeSpan.FromMilliseconds(500);

    public static readonly TimeSpan InboxInterval = TimeSpan.FromSeconds(1);

    /// <summary>Time kept back from the shutdown timeout to abandon calls that are still running.</summary>
    public static readonly TimeSpan ShutdownMargin = TimeSpan.FromSeconds(5);
}
