namespace PrinterRepair.BAH.Domain.Exceptions;

public sealed class InvoiceNotFoundException : DomainException
{
    public InvoiceNotFoundException(Guid invoiceId)
        : base("bah.invoice_not_found", $"Service invoice '{invoiceId}' was not found.")
    {
    }
}
