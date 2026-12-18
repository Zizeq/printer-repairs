using PrinterRepair.BAH.Domain.Exceptions;

namespace PrinterRepair.BAH.Domain.ValueObjects;

public sealed record TaxId
{
    private static readonly int[] NipWeights = [6, 5, 7, 2, 3, 4, 5, 6, 7];

    public string Value { get; }

    private TaxId(string value)
    {
        Value = value;
    }

    public static TaxId Parse(string? rawValue)
    {
        if (string.IsNullOrWhiteSpace(rawValue))
            throw new InvalidTaxIdException(rawValue ?? string.Empty);

        var normalized = rawValue.Replace("-", string.Empty, StringComparison.Ordinal)
            .Replace(" ", string.Empty, StringComparison.Ordinal)
            .Trim();

        if (normalized.Length != 10 || !normalized.All(char.IsAsciiDigit))
            throw new InvalidTaxIdException(rawValue);

        int sum = 0;
        for (int i = 0; i < 9; i++)
        {
            sum += (normalized[i] - '0') * NipWeights[i];
        }

        int checksum = sum % 11;
        if (checksum != normalized[9] - '0')
            throw new InvalidTaxIdException(rawValue);

        return new TaxId(normalized);
    }
}
