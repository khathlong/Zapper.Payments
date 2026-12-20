using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zapper.Payments.Domain.Entities;

namespace Zapper.Payments.Application.Persistence.Configurations;

internal sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.ToTable("payments");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.AppPaymentId).HasMaxLength(64);
        builder.Property(x => x.RequestHash).HasMaxLength(64).IsFixedLength();
        builder.Property(x => x.CustomerId).HasMaxLength(50);
        builder.Property(x => x.SubMerchantId).HasMaxLength(15);
        builder.Property(x => x.CurrencyCode).HasMaxLength(3).IsFixedLength().HasDefaultValue("ZAR");
        builder.Property(x => x.TransactionId).HasMaxLength(50);
        builder.Property(x => x.OrderNumber).HasMaxLength(12);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.RefundedAmount).HasDefaultValue(0L);
        builder.Property(x => x.ResponseSource).HasMaxLength(50);
        builder.Property(x => x.ResponseCode).HasMaxLength(3);
        builder.Property(x => x.ResponseDescription).HasMaxLength(50);
        builder.Property(x => x.ClientMessage).HasMaxLength(100);
        builder.Property(x => x.AuthCode).HasMaxLength(6);
        builder.Property(x => x.ReconId).HasMaxLength(50);
        builder.Property(x => x.Version).IsRowVersion();

        builder.HasOne<SubMerchant>()
            .WithMany()
            .HasForeignKey(x => x.SubMerchantId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.AppPaymentId).IsUnique();
        builder.HasIndex(x => x.TransactionId).IsUnique();
        builder.HasIndex(x => x.OrderNumber).IsUnique();
        builder.HasIndex(x => x.Status);
        builder.HasIndex(x => new { x.SubMerchantId, x.CreatedAt });
    }
}
