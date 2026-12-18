using Microsoft.EntityFrameworkCore;
using PrinterRepair.BAH.Application.Repositories;
using PrinterRepair.BAH.Domain.Aggregates;
using PrinterRepair.BAH.Infrastructure.Persistence;

namespace PrinterRepair.BAH.Infrastructure.Repositories;

internal sealed class SqlServiceInvoiceRepository : IServiceInvoiceRepository
{
    private readonly BahDbContext _dbContext;

    public SqlServiceInvoiceRepository(BahDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public Task<ServiceInvoice?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        _dbContext.ServiceInvoices.FirstOrDefaultAsync(i => i.Id == id, cancellationToken);

    public Task<ServiceInvoice?> GetByIdReadOnlyAsync(Guid id, CancellationToken cancellationToken = default) =>
        _dbContext.ServiceInvoices.AsNoTracking().FirstOrDefaultAsync(i => i.Id == id, cancellationToken);

    public Task<bool> ExistsForRepairTicketAsync(Guid repairTicketId, CancellationToken cancellationToken = default) =>
        _dbContext.ServiceInvoices.AsNoTracking().AnyAsync(i => i.RepairTicketId == repairTicketId, cancellationToken);

    public async Task AddAsync(ServiceInvoice invoice, CancellationToken cancellationToken = default) =>
        await _dbContext.ServiceInvoices.AddAsync(invoice, cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        _dbContext.SaveChangesAsync(cancellationToken);
}
