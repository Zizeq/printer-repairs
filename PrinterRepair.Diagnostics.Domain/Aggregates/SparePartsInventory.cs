using PrinterRepair.Diagnostics.Domain.Exceptions;
using PrinterRepair.Diagnostics.Domain.ValueObjects;

namespace PrinterRepair.Diagnostics.Domain.Aggregates;

public sealed class SparePartsInventory
{
    public Guid PartId { get; private set; }
    public string PartName { get; private set; }
    public PartQuantity StockLevel { get; private set; }

    private SparePartsInventory()
    {
        PartName = null!;
        StockLevel = PartQuantity.Of(0);
    }

    public SparePartsInventory(Guid partId, string partName, int initialStock)
    {
        if (string.IsNullOrWhiteSpace(partName))
            throw new ArgumentException("Part name cannot be empty.", nameof(partName));

        PartId = partId;
        PartName = partName.Trim();
        StockLevel = PartQuantity.Of(initialStock);
    }

    public void ReservePart(int quantity)
    {
        if (quantity <= 0)
            throw new InvalidQuantityException(quantity);

        if (quantity > StockLevel.Value)
            throw new InsufficientStockException(PartName);

        StockLevel = StockLevel.Decrease(quantity);
    }
}