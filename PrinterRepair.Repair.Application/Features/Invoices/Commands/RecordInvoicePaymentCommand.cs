using PrinterRepair.BAH.Application.Abstractions.Messaging;
using PrinterRepair.BAH.Application.DTOs;
using PrinterRepair.BAH.Application.Ports;
using PrinterRepair.BAH.Application.Repositories;
using PrinterRepair.BAH.Domain.Exceptions;
using PrinterRepair.BAH.Domain.ValueObjects;

namespace PrinterRepair.BAH.Application.Features.Invoices.Commands;

public sealed record RecordInvoicePaymentCommand(
    Guid InvoiceId,
    decimal Amount,
    string Currency,
    string PaymentMethodToken) : ICommand<PaymentConfirmationSnapshot>;

internal sealed class RecordInvoicePaymentCommandHandler
    : ICommandHandler<RecordInvoicePaymentCommand, PaymentConfirmationSnapshot>
{
    private readonly IServiceInvoiceRepository _repository;
    private readonly IPaymentGatewayPort _gatewayPort;

    public RecordInvoicePaymentCommandHandler(
        IServiceInvoiceRepository repository,
        IPaymentGatewayPort gatewayPort)
    {
        _repository = repository;
        _gatewayPort = gatewayPort;
    }

    public async Task<PaymentConfirmationSnapshot> HandleAsync(
        RecordInvoicePaymentCommand command,
        CancellationToken cancellationToken = default)
    {
        var invoice = await _repository.GetByIdAsync(command.InvoiceId, cancellationToken)
            ?? throw new InvoiceNotFoundException(command.InvoiceId);

        var paymentMoney = Money.Of(command.Amount, command.Currency);
        invoice.EnsureCanAcceptPayment(paymentMoney);

        GatewayChargeResult gatewayResult = await _gatewayPort.ChargeAsync(
            paymentMoney,
            command.PaymentMethodToken,
            cancellationToken);

        DateTimeOffset processedAtUtc = DateTimeOffset.UtcNow;

        if (gatewayResult.IsApproved)
        {
            invoice.RecordPayment(paymentMoney, processedAtUtc);

            return new PaymentConfirmationSnapshot(
                Guid.NewGuid(),
                invoice.Id,
                Authorized: true,
                invoice.Status,
                gatewayResult.TransactionId,
                FailureCode: null,
                processedAtUtc);
        }

        return new PaymentConfirmationSnapshot(
            Guid.NewGuid(),
            invoice.Id,
            Authorized: false,
            invoice.Status,
            GatewayReference: null,
            FailureCode: gatewayResult.DeclineCode ?? "bah.insufficient_funds",
            processedAtUtc);
    }
}
