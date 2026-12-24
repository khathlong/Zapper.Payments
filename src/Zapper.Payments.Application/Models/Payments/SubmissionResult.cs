namespace Zapper.Payments.Application.Models.Payments;

/// <param name="IsReplay">True when the payment already existed and nothing new was created.</param>
public sealed record SubmissionResult(PaymentResponse Payment, bool IsReplay);
