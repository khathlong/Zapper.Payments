using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zapper.Payments.Domain.Entities;

namespace Zapper.Payments.Infrastructure.Persistence.Configurations;

internal sealed class PaymentEventConfiguration : IEntityTypeConfiguration<PaymentEvent>
{
    public void Configure(EntityTypeBuilder<PaymentEvent> builder)
    {
        builder.ToTable("payment_events");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.EventType).HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.Source).HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.SourceEventKey).HasMaxLength(100);
        builder.Property(x => x.ResponseCode).HasMaxLength(3);
        builder.Property(x => x.AuthCode).HasMaxLength(6);
        builder.Property(x => x.ReconId).HasMaxLength(50);
        builder.Property(x => x.ClientMessage).HasMaxLength(100);
        builder.Property(x => x.ResponseSource).HasMaxLength(50);
        builder.Property(x => x.Reason).HasMaxLength(100);

        builder.HasOne<Payment>()
            .WithMany()
            .HasForeignKey(x => x.PaymentId)
            .OnDelete(DeleteBehavior.Restrict);

        // A second processing attempt cannot write a second row.
        builder.HasIndex(x => new { x.PaymentId, x.SourceEventKey }).IsUnique();
        builder.HasIndex(x => new { x.EventType, x.OccurredAt });
    }
}
