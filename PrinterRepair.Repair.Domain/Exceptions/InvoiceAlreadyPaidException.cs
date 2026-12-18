namespace PrinterRepair.BAH.Domain.Exceptions;

public sealed class InvoiceAlreadyPaidException : DomainException
{
    public InvoiceAlreadyPaidException(Guid invoiceId)
        : base("bah.invoice_already_paid", $"Service invoice '{invoiceId}' is already paid.")
    {
    }
}
