namespace PrinterRepair.BAH.Domain.Exceptions;

public sealed class InvoiceAlreadyHandedOverException : DomainException
{
    public InvoiceAlreadyHandedOverException(Guid invoiceId)
        : base(
            "bah.invoice_already_handed_over",
            $"Hardware for service invoice '{invoiceId}' has already been handed over.")
    {
    }
}
