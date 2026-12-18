namespace PrinterRepair.BAH.Domain.Exceptions;

public sealed class UnpaidInvoiceReleaseException : DomainException
{
    public UnpaidInvoiceReleaseException(Guid invoiceId)
        : base(
            "bah.invoice_unpaid_handover_forbidden",
            $"Repaired printer hardware cannot be released until service invoice '{invoiceId}' is fully paid.")
    {
    }
}
