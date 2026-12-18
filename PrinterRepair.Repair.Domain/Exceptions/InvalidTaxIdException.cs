namespace PrinterRepair.BAH.Domain.Exceptions;

public sealed class InvalidTaxIdException : DomainException
{
    public InvalidTaxIdException(string taxId)
        : base("bah.invalid_tax_id", $"Tax identifier '{taxId}' is not a valid 10-digit Polish NIP.")
    {
    }
}
