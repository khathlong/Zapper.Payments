namespace Zapper.Payments.Application.Constants;

/// <summary>The <c>type</c> URIs of the problems the app can receive.</summary>
public static class ProblemTypes
{
    public const string IdempotencyConflict = "https://zapper.example/problems/idempotency-conflict";
    public const string UnknownCustomer = "https://zapper.example/problems/unknown-customer";
    public const string UnknownSubMerchant = "https://zapper.example/problems/unknown-sub-merchant";
    public const string PaymentNotFound = "https://zapper.example/problems/payment-not-found";
    public const string ConcurrencyConflict = "https://zapper.example/problems/concurrency-conflict";
}
