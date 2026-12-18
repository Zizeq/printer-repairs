using PrinterRepair.BAH.Application.Abstractions.Messaging;
using PrinterRepair.BAH.Application.DTOs;
using PrinterRepair.BAH.Application.Repositories;
using PrinterRepair.BAH.Domain.Exceptions;

namespace PrinterRepair.BAH.Application.Features.Invoices.Queries;

public sealed record GetInvoiceByIdQuery(Guid InvoiceId) : IQuery<ServiceInvoiceSnapshot>;

internal sealed class GetInvoiceByIdQueryHandler
    : IQueryHandler<GetInvoiceByIdQuery, ServiceInvoiceSnapshot>
{
    private readonly IServiceInvoiceRepository _repository;

    public GetInvoiceByIdQueryHandler(IServiceInvoiceRepository repository)
    {
        _repository = repository;
    }

    public async Task<ServiceInvoiceSnapshot> HandleAsync(
        GetInvoiceByIdQuery query,
        CancellationToken cancellationToken = default)
    {
        var invoice = await _repository.GetByIdReadOnlyAsync(query.InvoiceId, cancellationToken)
            ?? throw new InvoiceNotFoundException(query.InvoiceId);

        return ServiceInvoiceSnapshot.FromDomain(invoice);
    }
}
