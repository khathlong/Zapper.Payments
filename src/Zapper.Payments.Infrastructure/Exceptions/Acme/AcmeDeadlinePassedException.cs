namespace Zapper.Payments.Infrastructure.Exceptions.Acme;

internal sealed class AcmeDeadlinePassedException() : Exception("The payment has passed its expiry.");
