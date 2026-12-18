namespace PrinterRepair.BAH.Domain.Exceptions;

public sealed class InvalidBillingCurrencyException : DomainException
{
    public InvalidBillingCurrencyException(string currency)
        : base("bah.invalid_currency", $"Billing currency '{currency}' is invalid or unsupported.")
    {
    }
}
