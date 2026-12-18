namespace PrinterRepair.BAH.Domain.Exceptions;

public sealed class InvoiceAlreadyExistsException : DomainException
{
    public InvoiceAlreadyExistsException(Guid repairTicketId)
        : base("bah.invoice_already_exists", $"A service invoice already exists for repair ticket '{repairTicketId}'.")
    {
    }
}
