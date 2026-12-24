using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zapper.Payments.Domain.Entities;

namespace Zapper.Payments.Infrastructure.Persistence.Configurations;

internal sealed class SubMerchantConfiguration : IEntityTypeConfiguration<SubMerchant>
{
    public void Configure(EntityTypeBuilder<SubMerchant> builder)
    {
        builder.ToTable("sub_merchants");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasMaxLength(15);
        builder.Property(x => x.TradingName).HasMaxLength(100);
        builder.Property(x => x.City).HasMaxLength(50);
        builder.Property(x => x.Region).HasMaxLength(10);
        builder.Property(x => x.Country).HasMaxLength(2).IsFixedLength();
        builder.Property(x => x.MerchantCategoryCode).HasMaxLength(4).IsFixedLength();
    }
}
