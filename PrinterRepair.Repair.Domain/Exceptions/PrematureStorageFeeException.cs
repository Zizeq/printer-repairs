namespace PrinterRepair.BAH.Domain.Exceptions;

public sealed class PrematureStorageFeeException : DomainException
{
    public PrematureStorageFeeException(Guid invoiceId, double daysUnclaimed)
        : base(
            "bah.premature_storage_fee",
            $"Storage fee cannot be applied to invoice '{invoiceId}' after {daysUnclaimed:F1} days; 14 free days have not elapsed.")
    {
    }
}
