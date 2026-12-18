using PrinterRepair.BAH.Domain.Aggregates;
using PrinterRepair.BAH.Domain.Exceptions;
using PrinterRepair.BAH.Domain.ValueObjects;

namespace PrinterRepair.BAH.Domain.Tests;

public sealed class ServiceInvoiceTests
{
    private static ServiceInvoice CreateIssuedInvoice(decimal amount = 150m, DateTimeOffset? issuedAt = null)
    {
        return ServiceInvoice.Issue(
            Guid.NewGuid(),
            Guid.NewGuid(),
            TaxId.Parse("5252344078"),
            "HP LaserJet Pro M404dn",
            Money.Of(amount, "PLN"),
            "Replaced fuser unit.",
            issuedAt);
    }

    [Fact]
    public void Issue_WhenValidInput_ShouldCreateIssuedInvoice()
    {
        // Arrange & Act
        var invoice = CreateIssuedInvoice(150m);

        // Assert
        Assert.NotEqual(Guid.Empty, invoice.Id);
        Assert.Equal("5252344078", invoice.BuyerTaxId.Value);
        Assert.Equal(150m, invoice.TotalAmount);
        Assert.Equal("PLN", invoice.Currency);
        Assert.Equal(InvoiceStatus.Issued, invoice.Status);
        Assert.False(invoice.IsPaid);
        Assert.False(invoice.IsReleased);
    }

    [Theory]
    [InlineData("EUR")]
    [InlineData("USD")]
    public void Issue_WhenCurrencyIsNotPln_ShouldThrowInvalidBillingCurrencyException(string currency)
    {
        // Act & Assert
        var ex = Assert.Throws<InvalidBillingCurrencyException>(() =>
            ServiceInvoice.Issue(
                Guid.NewGuid(),
                Guid.NewGuid(),
                TaxId.Parse("5252344078"),
                "HP LaserJet Pro",
                Money.Of(100m, currency)));

        Assert.Equal("bah.invalid_currency", ex.Code);
    }

    [Theory]
    [InlineData("1234567890")]
    [InlineData("123")]
    [InlineData("")]
    public void TaxIdParse_WhenInvalidNip_ShouldThrowInvalidTaxIdException(string invalidNip)
    {
        // Act & Assert
        var ex = Assert.Throws<InvalidTaxIdException>(() => TaxId.Parse(invalidNip));
        Assert.Equal("bah.invalid_tax_id", ex.Code);
    }

    [Fact]
    public void RecordPayment_WhenAmountMatchesTotal_ShouldMarkAsPaid()
    {
        // Arrange
        var invoice = CreateIssuedInvoice(100m);
        var paidAt = DateTimeOffset.UtcNow;

        // Act
        invoice.RecordPayment(Money.Of(100m, "PLN"), paidAt);

        // Assert
        Assert.True(invoice.IsPaid);
        Assert.Equal(InvoiceStatus.Paid, invoice.Status);
        Assert.Equal(paidAt, invoice.PaidAtUtc);
    }

    [Fact]
    public void RecordPayment_WhenAmountMismatches_ShouldThrowPaymentAmountMismatchExceptionAndKeepUnpaid()
    {
        // Arrange
        var invoice = CreateIssuedInvoice(100m);

        // Act & Assert
        var ex = Assert.Throws<PaymentAmountMismatchException>(() =>
            invoice.RecordPayment(Money.Of(90m, "PLN"), DateTimeOffset.UtcNow));

        Assert.Equal("bah.payment_amount_mismatch", ex.Code);
        Assert.False(invoice.IsPaid);
        Assert.Equal(InvoiceStatus.Issued, invoice.Status);
    }

    [Fact]
    public void ConfirmHandover_WhenNotPaid_ShouldThrowUnpaidInvoiceReleaseException()
    {
        // Arrange
        var invoice = CreateIssuedInvoice(100m);

        // Act & Assert
        var exception = Assert.Throws<UnpaidInvoiceReleaseException>(() =>
            invoice.ConfirmHandover(Guid.NewGuid(), "Jan Kowalski", null, DateTimeOffset.UtcNow));

        Assert.Equal("bah.invoice_unpaid_handover_forbidden", exception.Code);
        Assert.False(invoice.IsReleased);
        Assert.Equal(InvoiceStatus.Issued, invoice.Status);
    }

    [Fact]
    public void ConfirmHandover_WhenPaid_ShouldTransitionToHandedOver()
    {
        // Arrange
        var invoice = CreateIssuedInvoice(100m);
        invoice.RecordPayment(Money.Of(100m, "PLN"), DateTimeOffset.UtcNow);
        var handedOverAt = DateTimeOffset.UtcNow;

        // Act
        invoice.ConfirmHandover(Guid.NewGuid(), "Jan Kowalski", "Power cable included", handedOverAt);

        // Assert
        Assert.True(invoice.IsReleased);
        Assert.Equal(InvoiceStatus.HandedOver, invoice.Status);
        Assert.Equal(handedOverAt, invoice.HandedOverAtUtc);
    }

    [Fact]
    public void ApplyStorageFee_WhenUnder14Days_ShouldThrowPrematureStorageFeeException()
    {
        // Arrange
        var issuedAt = DateTimeOffset.UtcNow;
        var invoice = CreateIssuedInvoice(100m, issuedAt);

        // Act & Assert
        var ex = Assert.Throws<PrematureStorageFeeException>(() =>
            invoice.ApplyStorageFee(issuedAt.AddDays(10), 10m));

        Assert.Equal("bah.premature_storage_fee", ex.Code);
        Assert.Equal(0m, invoice.StorageFee);
    }

    [Fact]
    public void ApplyStorageFee_WhenOver14Days_ShouldCalculateFee()
    {
        // Arrange
        var issuedAt = DateTimeOffset.UtcNow.AddDays(-16.5);
        var invoice = CreateIssuedInvoice(100m, issuedAt);
        decimal dailyFee = 10m;

        // Act
        invoice.ApplyStorageFee(DateTimeOffset.UtcNow, dailyFee);

        // Assert
        Assert.Equal(20m, invoice.StorageFee);
        Assert.Equal(120m, invoice.TotalAmount);
        Assert.Equal(InvoiceStatus.StorageFeeApplied, invoice.Status);
    }
}
