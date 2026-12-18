using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PrinterRepair.BAH.Domain.Aggregates;
using PrinterRepair.BAH.Domain.ValueObjects;

namespace PrinterRepair.BAH.Infrastructure.Persistence.Configurations;

internal sealed class ServiceInvoiceConfiguration : IEntityTypeConfiguration<ServiceInvoice>
{
    public void Configure(EntityTypeBuilder<ServiceInvoice> builder)
    {
        builder.ToTable("ServiceInvoices", schema: "bah");

        builder.HasKey(i => i.Id);

        builder.Property(i => i.Id)
            .ValueGeneratedNever();

        builder.Property(i => i.RepairTicketId)
            .IsRequired();

        builder.HasIndex(i => i.RepairTicketId)
            .IsUnique();

        builder.Property(i => i.ClientId)
            .IsRequired();

        builder.Property(i => i.BuyerTaxId)
            .HasConversion(
                taxId => taxId.Value,
                value => TaxId.Parse(value))
            .HasMaxLength(10)
            .IsFixedLength()
            .IsRequired();

        builder.Property(i => i.PrinterModel)
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(i => i.DiagnosticSummary)
            .HasMaxLength(500);

        builder.Property(i => i.RepairCost)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(i => i.StorageFee)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Ignore(i => i.TotalAmount);

        builder.Property(i => i.Currency)
            .HasMaxLength(3)
            .IsFixedLength()
            .IsRequired();

        builder.Property(i => i.Status)
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(i => i.IsPaid)
            .IsRequired();

        builder.Property(i => i.IsReleased)
            .IsRequired();

        builder.Property(i => i.IssuedAtUtc)
            .IsRequired();

        builder.Property(i => i.PickupRecipientName)
            .HasMaxLength(120);

        builder.Property(i => i.HandoverNotes)
            .HasMaxLength(300);
    }
}
