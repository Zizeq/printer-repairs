using PrinterRepair.BAH.Domain.Aggregates;

namespace PrinterRepair.BAH.Application.DTOs;

public sealed record ServiceInvoiceSnapshot(
    Guid InvoiceId,
    Guid RepairTicketId,
    Guid ClientId,
    string BuyerTaxId,
    decimal TotalAmount,
    decimal StorageFeeAmount,
    string Currency,
    InvoiceStatus Status,
    bool IsPaid,
    DateTimeOffset IssuedAtUtc,
    DateTimeOffset? PaidAtUtc,
    DateTimeOffset? HandedOverAtUtc)
{
    public static ServiceInvoiceSnapshot FromDomain(ServiceInvoice invoice) =>
        new(
            invoice.Id,
            invoice.RepairTicketId,
            invoice.ClientId,
            invoice.BuyerTaxId.Value,
            invoice.TotalAmount,
            invoice.StorageFee,
            invoice.Currency,
            invoice.Status,
            invoice.IsPaid,
            invoice.IssuedAtUtc,
            invoice.PaidAtUtc,
            invoice.HandedOverAtUtc);
}

public sealed record PaymentConfirmationSnapshot(
    Guid PaymentId,
    Guid InvoiceId,
    bool Authorized,
    InvoiceStatus Status,
    string? GatewayReference,
    string? FailureCode,
    DateTimeOffset ProcessedAtUtc);
