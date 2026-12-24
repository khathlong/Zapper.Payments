using Microsoft.AspNetCore.Http.HttpResults;
using Zapper.Payments.Api.Constants;
using Zapper.Payments.Api.Helpers.OpenApi;
using Zapper.Payments.Application.Enums.Payments;
using Zapper.Payments.Application.Interfaces.Payments;
using Zapper.Payments.Application.Models.Payments;

namespace Zapper.Payments.Api.Endpoints;

public static class PaymentEndpoints
{
    public static IEndpointRouteBuilder MapPaymentEndpoints(this IEndpointRouteBuilder app)
    {
        var payments = app.MapGroup("/payments").WithTags("Payments");

        payments.MapPost("/", SubmitAsync)
            .WithSummary("Submit a payment")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .AddOpenApiOperationTransformer(PaymentOpenApiExampleHelper.AddSubmissionExamplesAsync);

        payments.MapGet("/{appPaymentId}", GetAsync)
            .WithSummary("Get a payment's current state")
            .ProducesProblem(StatusCodes.Status404NotFound);

        return app;
    }

    private static async Task<Results<Accepted<PaymentResponse>, Ok<PaymentResponse>>> SubmitAsync(
        SubmitPaymentRequest request,
        IPaymentSubmissionService payments,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        // So that a problem response can name the payment.
        httpContext.Items[ProblemDetailsConstants.AppPaymentIdKey] = request.AppPaymentId;

        var (payment, isReplay) = await payments.SubmitAsync(request, cancellationToken);
        var location = $"/payments/{payment.AppPaymentId}";

        if (!isReplay)
        {
            SetRetryAfter(httpContext, payment, seconds: 1);
            return TypedResults.Accepted(location, payment);
        }

        httpContext.Response.Headers.Location = location;
        SetRetryAfter(httpContext, payment, seconds: 1);
        return TypedResults.Ok(payment);
    }

    private static async Task<Ok<PaymentResponse>> GetAsync(
        string appPaymentId,
        IPaymentQueryService payments,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var payment = await payments.GetAsync(appPaymentId, cancellationToken);
        SetRetryAfter(httpContext, payment, seconds: 2);
        return TypedResults.Ok(payment);
    }

    private static void SetRetryAfter(HttpContext httpContext, PaymentResponse payment, int seconds)
    {
        if (payment.Status == PaymentStatusView.Processing)
        {
            httpContext.Response.Headers.RetryAfter = seconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
