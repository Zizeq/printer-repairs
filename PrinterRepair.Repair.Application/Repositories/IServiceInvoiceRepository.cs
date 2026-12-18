using PrinterRepair.BAH.Domain.Aggregates;

namespace PrinterRepair.BAH.Application.Repositories;

public interface IServiceInvoiceRepository
{
    Task<ServiceInvoice?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<ServiceInvoice?> GetByIdReadOnlyAsync(Guid id, CancellationToken cancellationToken = default);
    Task<bool> ExistsForRepairTicketAsync(Guid repairTicketId, CancellationToken cancellationToken = default);
    Task AddAsync(ServiceInvoice invoice, CancellationToken cancellationToken = default);
    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
