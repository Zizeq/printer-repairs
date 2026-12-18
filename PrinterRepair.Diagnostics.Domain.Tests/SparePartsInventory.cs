using PrinterRepair.Diagnostics.Domain.Aggregates;
using PrinterRepair.Diagnostics.Domain.Exceptions;

namespace PrinterRepair.Diagnostics.Domain.Tests;

public class SparePartsInventoryTests
{
    [Fact]
    public void ReservePart_WhenStockIsSufficient_ShouldDecreaseStock()
    {
        // Arrange
        var inventory = new SparePartsInventory(Guid.NewGuid(), "Fuser Unit", 5);

        // Act
        inventory.ReservePart(2);

        // Assert
        Assert.Equal(3, inventory.StockLevel.Value);
    }

    [Fact]
    public void ReservePart_WhenStockIsInsufficient_ShouldThrowInsufficientStockExceptionAndKeepStateUnchanged()
    {
        // Arrange
        var inventory = new SparePartsInventory(Guid.NewGuid(), "Fuser Unit", 1);

        // Act & Assert
        var exception = Assert.Throws<InsufficientStockException>(() =>
            inventory.ReservePart(2));

        Assert.Equal("diagnostics.insufficient_stock", exception.Code);
        Assert.Equal(1, inventory.StockLevel.Value);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-2)]
    public void ReservePart_WhenQuantityIsNotPositive_ShouldThrowInvalidQuantityExceptionAndKeepStateUnchanged(int invalidQuantity)
    {
        // Arrange
        var inventory = new SparePartsInventory(Guid.NewGuid(), "Fuser Unit", 5);

        // Act & Assert
        var exception = Assert.Throws<InvalidQuantityException>(() =>
            inventory.ReservePart(invalidQuantity));

        Assert.Equal("diagnostics.invalid_quantity", exception.Code);
        Assert.Equal(5, inventory.StockLevel.Value);
    }
}