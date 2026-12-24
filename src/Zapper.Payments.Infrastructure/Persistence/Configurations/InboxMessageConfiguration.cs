using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zapper.Payments.Domain.Entities;

namespace Zapper.Payments.Infrastructure.Persistence.Configurations;

internal sealed class InboxMessageConfiguration : IEntityTypeConfiguration<InboxMessage>
{
    public void Configure(EntityTypeBuilder<InboxMessage> builder)
    {
        builder.ToTable("inbox_messages");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Source).HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.DedupeKey).HasMaxLength(150);
        builder.Property(x => x.RawBody).HasColumnType("text");
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.TraceParent).HasMaxLength(55);
        builder.Property(x => x.BodyEncoding).HasMaxLength(10).HasDefaultValue("utf8");
        builder.Property(x => x.AvailableAt).HasDefaultValueSql("now()");
        builder.Property(x => x.LockedBy).HasMaxLength(100);
        builder.Property(x => x.ParkedReason).HasMaxLength(100);
        builder.Property(x => x.FailureCount).HasDefaultValue(0);
        builder.Property(x => x.Version).IsRowVersion();

        builder.HasIndex(x => new { x.Source, x.DedupeKey }).IsUnique();
        // What the inbox processor claims (spec 03 §5.1).
        builder.HasIndex(x => x.AvailableAt).HasFilter("status = 'Pending'");
    }
}
