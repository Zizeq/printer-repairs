using PrinterRepair.BAH.Application.Abstractions.Messaging;
using PrinterRepair.BAH.Application.DTOs;
using PrinterRepair.BAH.Application.Repositories;
using PrinterRepair.BAH.Domain.Aggregates;
using PrinterRepair.BAH.Domain.Exceptions;
using PrinterRepair.BAH.Domain.ValueObjects;

namespace PrinterRepair.BAH.Application.Features.Invoices.Commands;

public sealed record IssueInvoiceCommand(
    Guid RepairTicketId,
    Guid ClientId,
    string BuyerTaxId,
    string PrinterModel,
    decimal TotalAmount,
    string Currency,
    string? DiagnosticSummary) : ICommand<ServiceInvoiceSnapshot>;

internal sealed class IssueInvoiceCommandHandler
    : ICommandHandler<IssueInvoiceCommand, ServiceInvoiceSnapshot>
{
    private readonly IServiceInvoiceRepository _repository;

    public IssueInvoiceCommandHandler(IServiceInvoiceRepository repository)
    {
        _repository = repository;
    }

    public async Task<ServiceInvoiceSnapshot> HandleAsync(
        IssueInvoiceCommand command,
        CancellationToken cancellationToken = default)
    {
        if (await _repository.ExistsForRepairTicketAsync(command.RepairTicketId, cancellationToken))
            throw new InvoiceAlreadyExistsException(command.RepairTicketId);

        var buyerTaxId = TaxId.Parse(command.BuyerTaxId);
        var repairCost = Money.Of(command.TotalAmount, command.Currency);

        var invoice = ServiceInvoice.Issue(
            command.RepairTicketId,
            command.ClientId,
            buyerTaxId,
            command.PrinterModel,
            repairCost,
            command.DiagnosticSummary);

        await _repository.AddAsync(invoice, cancellationToken);

        return ServiceInvoiceSnapshot.FromDomain(invoice);
    }
}
