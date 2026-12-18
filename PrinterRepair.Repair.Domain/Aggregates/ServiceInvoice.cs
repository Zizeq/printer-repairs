using PrinterRepair.BAH.Domain.Exceptions;
using PrinterRepair.BAH.Domain.ValueObjects;

namespace PrinterRepair.BAH.Domain.Aggregates;

public sealed class ServiceInvoice
{
    public Guid Id { get; private set; }
    public Guid RepairTicketId { get; private set; }
    public Guid ClientId { get; private set; }
    public TaxId BuyerTaxId { get; private set; }
    public string PrinterModel { get; private set; }
    public string? DiagnosticSummary { get; private set; }
    public decimal RepairCost { get; private set; }
    public decimal StorageFee { get; private set; }
    public decimal TotalAmount => RepairCost + StorageFee;
    public string Currency { get; private set; }
    public InvoiceStatus Status { get; private set; }
    public bool IsPaid { get; private set; }
    public bool IsReleased { get; private set; }
    public DateTimeOffset IssuedAtUtc { get; private set; }
    public DateTimeOffset? PaidAtUtc { get; private set; }
    public DateTimeOffset? HandedOverAtUtc { get; private set; }
    public Guid? ReleasedByStaffId { get; private set; }
    public string? PickupRecipientName { get; private set; }
    public string? HandoverNotes { get; private set; }

    private ServiceInvoice()
    {
        BuyerTaxId = null!;
        PrinterModel = null!;
        Currency = null!;
    }

    private ServiceInvoice(
        Guid id,
        Guid repairTicketId,
        Guid clientId,
        TaxId buyerTaxId,
        string printerModel,
        string? diagnosticSummary,
        decimal repairCost,
        string currency,
        DateTimeOffset issuedAtUtc)
    {
        Id = id;
        RepairTicketId = repairTicketId;
        ClientId = clientId;
        BuyerTaxId = buyerTaxId;
        PrinterModel = printerModel;
        DiagnosticSummary = diagnosticSummary;
        RepairCost = repairCost;
        StorageFee = 0m;
        Currency = currency;
        Status = InvoiceStatus.Issued;
        IsPaid = false;
        IsReleased = false;
        IssuedAtUtc = issuedAtUtc;
    }

    public static ServiceInvoice Issue(
        Guid repairTicketId,
        Guid clientId,
        TaxId buyerTaxId,
        string printerModel,
        Money repairCost,
        string? diagnosticSummary = null,
        DateTimeOffset? issuedAtUtc = null)
    {
        if (repairTicketId == Guid.Empty)
            throw new ArgumentException("Repair ticket ID cannot be empty.", nameof(repairTicketId));

        if (clientId == Guid.Empty)
            throw new ArgumentException("Client ID cannot be empty.", nameof(clientId));

        ArgumentNullException.ThrowIfNull(buyerTaxId);
        ArgumentNullException.ThrowIfNull(repairCost);

        var trimmedModel = (printerModel ?? string.Empty).Trim();
        if (trimmedModel.Length < 2 || trimmedModel.Length > 100)
            throw new ArgumentException("Printer model must be between 2 and 100 characters.", nameof(printerModel));

        if (repairCost.Amount <= 0m)
            throw new InvalidInvoiceAmountException(repairCost.Amount);

        if (!string.Equals(repairCost.Currency, "PLN", StringComparison.Ordinal))
            throw new InvalidBillingCurrencyException(repairCost.Currency);

        string? normalizedSummary = string.IsNullOrWhiteSpace(diagnosticSummary)
            ? null
            : diagnosticSummary.Trim();

        if (normalizedSummary is { Length: > 500 })
            throw new ArgumentException("Diagnostic summary cannot exceed 500 characters.", nameof(diagnosticSummary));

        return new ServiceInvoice(
            Guid.NewGuid(),
            repairTicketId,
            clientId,
            buyerTaxId,
            trimmedModel,
            normalizedSummary,
            repairCost.Amount,
            repairCost.Currency,
            issuedAtUtc ?? DateTimeOffset.UtcNow);
    }

    public void EnsureCanAcceptPayment(Money paymentAmount)
    {
        ArgumentNullException.ThrowIfNull(paymentAmount);

        if (IsPaid || Status is InvoiceStatus.Paid or InvoiceStatus.HandedOver)
            throw new InvoiceAlreadyPaidException(Id);

        if (!string.Equals(paymentAmount.Currency, Currency, StringComparison.Ordinal))
            throw new InvalidBillingCurrencyException(paymentAmount.Currency);

        if (paymentAmount.Amount != TotalAmount)
            throw new PaymentAmountMismatchException(TotalAmount, paymentAmount.Amount);
    }

    public void RecordPayment(Money paymentAmount, DateTimeOffset paidAtUtc)
    {
        EnsureCanAcceptPayment(paymentAmount);

        IsPaid = true;
        Status = InvoiceStatus.Paid;
        PaidAtUtc = paidAtUtc;
    }

    public void ConfirmHandover(
        Guid releasedByStaffId,
        string pickupRecipientName,
        string? handoverNotes,
        DateTimeOffset handedOverAtUtc)
    {
        if (IsReleased || Status == InvoiceStatus.HandedOver)
            throw new InvoiceAlreadyHandedOverException(Id);

        if (!IsPaid)
            throw new UnpaidInvoiceReleaseException(Id);

        if (releasedByStaffId == Guid.Empty)
            throw new ArgumentException("ReleasedByStaffId cannot be empty.", nameof(releasedByStaffId));

        var trimmedRecipient = (pickupRecipientName ?? string.Empty).Trim();
        if (trimmedRecipient.Length < 2 || trimmedRecipient.Length > 120)
            throw new ArgumentException("Pickup recipient name must be between 2 and 120 characters.", nameof(pickupRecipientName));

        string? normalizedNotes = string.IsNullOrWhiteSpace(handoverNotes)
            ? null
            : handoverNotes.Trim();

        if (normalizedNotes is { Length: > 300 })
            throw new ArgumentException("Handover notes cannot exceed 300 characters.", nameof(handoverNotes));

        IsReleased = true;
        Status = InvoiceStatus.HandedOver;
        HandedOverAtUtc = handedOverAtUtc;
        ReleasedByStaffId = releasedByStaffId;
        PickupRecipientName = trimmedRecipient;
        HandoverNotes = normalizedNotes;
    }

    public void ApplyStorageFee(DateTimeOffset currentDateUtc, decimal dailyFeeRate)
    {
        if (dailyFeeRate < 0m)
            throw new ArgumentOutOfRangeException(nameof(dailyFeeRate), "Daily fee rate cannot be negative.");

        var daysUnclaimed = (currentDateUtc - IssuedAtUtc).TotalDays;
        if (daysUnclaimed <= 14)
            throw new PrematureStorageFeeException(Id, daysUnclaimed);

        if (!IsReleased)
        {
            var chargeableDays = (int)Math.Floor(daysUnclaimed - 14);
            StorageFee = decimal.Round(chargeableDays * dailyFeeRate, 2, MidpointRounding.ToEven);

            if (!IsPaid)
                Status = InvoiceStatus.StorageFeeApplied;
        }
    }
}
