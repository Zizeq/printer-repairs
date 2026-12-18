using PrinterRepair.BAH.Domain.Exceptions;

namespace PrinterRepair.BAH.Domain.ValueObjects;

public sealed record Money
{
    public decimal Amount { get; }
    public string Currency { get; }

    private Money(decimal amount, string currency)
    {
        Amount = decimal.Round(amount, 2, MidpointRounding.ToEven);
        Currency = currency;
    }

    public static Money Of(decimal amount, string currency)
    {
        if (amount < 0m)
            throw new InvalidInvoiceAmountException(amount);

        if (string.IsNullOrWhiteSpace(currency) || currency.Trim().Length != 3)
            throw new InvalidBillingCurrencyException(currency ?? string.Empty);

        var normalized = currency.Trim().ToUpperInvariant();
        if (!normalized.All(char.IsAsciiLetterUpper))
            throw new InvalidBillingCurrencyException(currency);

        return new Money(amount, normalized);
    }

    public Money Add(Money other)
    {
        if (!string.Equals(Currency, other.Currency, StringComparison.Ordinal))
            throw new InvalidBillingCurrencyException(other.Currency);

        return new Money(Amount + other.Amount, Currency);
    }
}
