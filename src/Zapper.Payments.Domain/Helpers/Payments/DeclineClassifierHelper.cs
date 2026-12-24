namespace Zapper.Payments.Domain.Helpers.Payments;

public static class DeclineClassifierHelper
{
    /// <summary>Retryable means the app may submit a new payment; nothing is resent by us.</summary>
    public static bool IsRetryable(string? responseCode) => responseCode == "91";
}
