using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zapper.Payments.Domain.Entities;

namespace Zapper.Payments.Infrastructure.Persistence.Configurations;

internal sealed class StoredCardConfiguration : IEntityTypeConfiguration<StoredCard>
{
    public void Configure(EntityTypeBuilder<StoredCard> builder)
    {
        builder.ToTable("stored_cards");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.CustomerId).HasMaxLength(50);
        builder.Property(x => x.Token).HasMaxLength(100);
        builder.Property(x => x.Email).HasMaxLength(254);

        // One active card per customer: the app request identifies the customer, not a card.
        builder.HasIndex(x => x.CustomerId).IsUnique().HasFilter("is_active = true");
    }
}
