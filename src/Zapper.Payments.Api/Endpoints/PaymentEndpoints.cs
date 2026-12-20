namespace Zapper.Payments.Api.Endpoints;

public static class PaymentEndpoints
{
    public static IEndpointRouteBuilder MapPaymentEndpoints(this IEndpointRouteBuilder app)
    {
        // POST /payments and GET /payments/{appPaymentId} arrive with their specs.
        app.MapGroup("/payments").WithTags("Payments");
        return app;
    }
}
