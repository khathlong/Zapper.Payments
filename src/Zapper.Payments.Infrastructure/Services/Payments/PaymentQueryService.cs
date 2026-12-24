using Microsoft.EntityFrameworkCore;
using Zapper.Payments.Application.Exceptions.Payments;
using Zapper.Payments.Application.Interfaces.Payments;
using Zapper.Payments.Application.Models.Payments;
using Zapper.Payments.Infrastructure.Helpers.Payments;
using Zapper.Payments.Infrastructure.Persistence;

namespace Zapper.Payments.Infrastructure.Services.Payments;

/// <summary>Reads the stored projection; events are not replayed.</summary>
internal sealed class PaymentQueryService(PaymentsDbContext db) : IPaymentQueryService
{
    public async Task<PaymentResponse> GetAsync(string appPaymentId, CancellationToken cancellationToken)
    {
        var payment = await db.Payments
            .AsNoTracking()
            .SingleOrDefaultAsync(p => p.AppPaymentId == appPaymentId, cancellationToken)
            ?? throw new PaymentNotFoundException();

        return PaymentResponseHelper.ToResponse(payment);
    }
}
