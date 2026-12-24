namespace Zapper.Payments.Application.Exceptions.Notifications;

public sealed class WebhookInboxUnavailableException(string message, Exception innerException)
    : Exception(message, innerException);
