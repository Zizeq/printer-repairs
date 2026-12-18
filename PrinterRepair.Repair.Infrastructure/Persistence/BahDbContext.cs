using Microsoft.EntityFrameworkCore;
using PrinterRepair.BAH.Domain.Aggregates;

namespace PrinterRepair.BAH.Infrastructure.Persistence;

internal sealed class BahDbContext : DbContext
{
    public BahDbContext(DbContextOptions<BahDbContext> options)
        : base(options)
    {
    }

    public DbSet<ServiceInvoice> ServiceInvoices => Set<ServiceInvoice>();
    public DbSet<IdempotentRequestRecord> IdempotentRequests => Set<IdempotentRequestRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(BahDbContext).Assembly);
    }
}
