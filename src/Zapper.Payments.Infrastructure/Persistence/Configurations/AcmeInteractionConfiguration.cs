using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zapper.Payments.Domain.Entities;

namespace Zapper.Payments.Infrastructure.Persistence.Configurations;

internal sealed class AcmeInteractionConfiguration : IEntityTypeConfiguration<AcmeInteraction>
{
    public void Configure(EntityTypeBuilder<AcmeInteraction> builder)
    {
        builder.ToTable("acme_interactions");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Direction).HasConversion<string>().HasMaxLength(10);
        builder.Property(x => x.Operation).HasConversion<string>().HasMaxLength(30);
        builder.Property(x => x.OurMessageId).HasMaxLength(50);
        builder.Property(x => x.AcmeMessageId).HasMaxLength(50);
        builder.Property(x => x.RequestBody).HasColumnType("jsonb");
        builder.Property(x => x.ResponseBody).HasColumnType("jsonb");

        builder.HasIndex(x => new { x.PaymentId, x.OccurredAt });
    }
}
