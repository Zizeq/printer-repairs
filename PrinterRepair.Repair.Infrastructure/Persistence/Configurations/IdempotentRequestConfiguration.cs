using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace PrinterRepair.BAH.Infrastructure.Persistence.Configurations;

internal sealed class IdempotentRequestConfiguration : IEntityTypeConfiguration<IdempotentRequestRecord>
{
    public void Configure(EntityTypeBuilder<IdempotentRequestRecord> builder)
    {
        builder.ToTable("IdempotentRequests", schema: "bah");

        builder.HasKey(r => new { r.IdempotencyKey, r.RequestPath });

        builder.Property(r => r.RequestPath)
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(r => r.RequestPayloadHash)
            .HasMaxLength(64)
            .IsFixedLength()
            .IsRequired();

        builder.Property(r => r.ResponseStatusCode)
            .IsRequired();

        builder.Property(r => r.ResponseBodyJson)
            .IsRequired();

        builder.Property(r => r.CreatedAtUtc)
            .IsRequired();

        builder.Property(r => r.ExpiresAtUtc)
            .IsRequired();

        builder.HasIndex(r => r.ExpiresAtUtc);
    }
}
