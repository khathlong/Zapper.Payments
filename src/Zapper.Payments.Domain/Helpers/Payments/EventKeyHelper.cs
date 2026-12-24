using System.Security.Cryptography;
using System.Text;
using Zapper.Payments.Domain.Constants;

namespace Zapper.Payments.Domain.Helpers.Payments;

/// <summary>The only way to build a <c>SourceEventKey</c>: the same fact always gets the same key.</summary>
public static class EventKeyHelper
{
    public static string Created() => "created";

    public static string Submitted(int attempt) => Limit(FormattableString.Invariant($"submitted:{attempt}"));

    public static string SyncResponse(int attempt) => Limit(FormattableString.Invariant($"sync:{attempt}"));

    public static string Reconciler(string responseCode) => Limit($"rttq:{responseCode}");

    public static string PaymentAdvice(string dedupeKey) => Limit($"advice:{dedupeKey}");

    public static string TransactionStatus(string transactionUuid) => Limit($"status:{transactionUuid}");

    public static string Unknown(string reason, int attempt) =>
        Limit(FormattableString.Invariant($"unknown:{reason}:{attempt}"));

    public static string Expired() => "expired";

    public static string Failed(string reason) => Limit($"failed:{reason}");

    public static string Anomaly(string reason, string? relatedKey = null) =>
        Limit($"anomaly:{reason}:{relatedKey ?? "payment"}");

    private static string Limit(string key) => key.Length <= EventKeyConstants.MaxLength
        ? key
        : "h:" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
}
