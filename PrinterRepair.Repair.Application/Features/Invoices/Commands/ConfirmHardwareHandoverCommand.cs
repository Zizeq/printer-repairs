using PrinterRepair.BAH.Application.Abstractions.Messaging;
using PrinterRepair.BAH.Application.DTOs;
using PrinterRepair.BAH.Application.Repositories;
using PrinterRepair.BAH.Domain.Exceptions;

namespace PrinterRepair.BAH.Application.Features.Invoices.Commands;

public sealed record ConfirmHardwareHandoverCommand(
    Guid InvoiceId,
    Guid ReleasedByStaffId,
    string PickupRecipientName,
    string? HandoverNotes) : ICommand<ServiceInvoiceSnapshot>;

internal sealed class ConfirmHardwareHandoverCommandHandler
    : ICommandHandler<ConfirmHardwareHandoverCommand, ServiceInvoiceSnapshot>
{
    private readonly IServiceInvoiceRepository _repository;

    public ConfirmHardwareHandoverCommandHandler(IServiceInvoiceRepository repository)
    {
        _repository = repository;
    }

    public async Task<ServiceInvoiceSnapshot> HandleAsync(
        ConfirmHardwareHandoverCommand command,
        CancellationToken cancellationToken = default)
    {
        var invoice = await _repository.GetByIdAsync(command.InvoiceId, cancellationToken)
            ?? throw new InvoiceNotFoundException(command.InvoiceId);

        invoice.ConfirmHandover(
            command.ReleasedByStaffId,
            command.PickupRecipientName,
            command.HandoverNotes,
            DateTimeOffset.UtcNow);

        return ServiceInvoiceSnapshot.FromDomain(invoice);
    }
}
