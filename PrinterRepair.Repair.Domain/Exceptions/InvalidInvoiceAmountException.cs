namespace PrinterRepair.BAH.Domain.Exceptions;

public sealed class InvalidInvoiceAmountException : DomainException
{
    public InvalidInvoiceAmountException(decimal amount)
        : base("bah.invalid_invoice_amount", $"Invoice amount '{amount}' is invalid.")
    {
    }
}
