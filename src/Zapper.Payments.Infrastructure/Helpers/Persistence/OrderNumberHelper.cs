using Microsoft.EntityFrameworkCore;
using Zapper.Payments.Infrastructure.Constants;
using Zapper.Payments.Infrastructure.Persistence;

namespace Zapper.Payments.Infrastructure.Helpers.Persistence;

internal static class OrderNumberHelper
{
    /// <summary>"ZP" and ten digits from <c>order_number_seq</c>.</summary>
    public static async Task<string> NextOrderNumberAsync(
        this PaymentsDbContext db, CancellationToken cancellationToken)
    {
        // ToListAsync runs the statement as written; a composed query would wrap nextval in a subquery.
        var next = await db.Database
            .SqlQueryRaw<long>($"SELECT nextval('{PersistenceConstants.OrderNumberSequence}') AS \"Value\"")
            .ToListAsync(cancellationToken);
        return FormattableString.Invariant($"ZP{next[0]:D10}");
    }
}
