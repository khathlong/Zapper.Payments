using Microsoft.EntityFrameworkCore;
using Zapper.Payments.Domain.Entities;

namespace Zapper.Payments.Application.Persistence;

public sealed class PaymentsDbContext(DbContextOptions<PaymentsDbContext> options) : DbContext(options)
{
    public const string OrderNumberSequence = "order_number_seq";

    public DbSet<SubMerchant> SubMerchants => Set<SubMerchant>();
    public DbSet<StoredCard> StoredCards => Set<StoredCard>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<PaymentEvent> PaymentEvents => Set<PaymentEvent>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    public DbSet<InboxMessage> InboxMessages => Set<InboxMessage>();
    public DbSet<AcmeInteraction> AcmeInteractions => Set<AcmeInteraction>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        modelBuilder.HasSequence<long>(OrderNumberSequence);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PaymentsDbContext).Assembly);
    }
}
