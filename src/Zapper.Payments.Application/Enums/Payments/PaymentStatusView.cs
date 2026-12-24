using System.Text.Json.Serialization;

namespace Zapper.Payments.Application.Enums.Payments;

/// <summary>The status the app sees. Everything still in flight is <see cref="Processing"/>.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<PaymentStatusView>))]
public enum PaymentStatusView
{
    Processing,
    Approved,
    Declined,
    Failed,
    Reversed,
    PartiallyRefunded,
    Refunded,
}
