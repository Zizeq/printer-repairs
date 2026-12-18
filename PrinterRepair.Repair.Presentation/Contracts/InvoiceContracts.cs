using System.ComponentModel.DataAnnotations;
using PrinterRepair.BAH.Domain.Aggregates;

namespace PrinterRepair.BAH.Presentation.Contracts;

public sealed record IssueInvoiceRequest : IValidatableObject
{
    [Required]
    public Guid RepairTicketId { get; init; }

    [Required]
    public Guid ClientId { get; init; }

    [Required]
    [RegularExpression("^[0-9]{10}$", ErrorMessage = "BuyerTaxId must be a 10-digit Polish NIP without hyphens.")]
    public string BuyerTaxId { get; init; } = string.Empty;

    [Required]
    [StringLength(100, MinimumLength = 2)]
    public string PrinterModel { get; init; } = string.Empty;

    [Range(0.01, 1_000_000.00)]
    public decimal TotalAmount { get; init; }

    [Required]
    [RegularExpression("^[A-Z]{3}$", ErrorMessage = "Currency must match ISO-4217 pattern ^[A-Z]{3}$.")]
    public string Currency { get; init; } = string.Empty;

    [StringLength(500)]
    public string? DiagnosticSummary { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (RepairTicketId == Guid.Empty)
            yield return new ValidationResult("RepairTicketId must be a non-empty UUID.", [nameof(RepairTicketId)]);

        if (ClientId == Guid.Empty)
            yield return new ValidationResult("ClientId must be a non-empty UUID.", [nameof(ClientId)]);
    }
}

public sealed record RecordInvoicePaymentRequest
{
    [Range(0.01, 1_000_000.00)]
    public decimal Amount { get; init; }

    [Required]
    [RegularExpression("^[A-Z]{3}$", ErrorMessage = "Currency must match ISO-4217 pattern ^[A-Z]{3}$.")]
    public string Currency { get; init; } = string.Empty;

    [Required]
    [StringLength(128, MinimumLength = 8)]
    public string PaymentMethodToken { get; init; } = string.Empty;
}

public sealed record ConfirmHardwareHandoverRequest : IValidatableObject
{
    [Required]
    public Guid ReleasedByStaffId { get; init; }

    [Required]
    [StringLength(120, MinimumLength = 2)]
    public string PickupRecipientName { get; init; } = string.Empty;

    [StringLength(300)]
    public string? HandoverNotes { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (ReleasedByStaffId == Guid.Empty)
            yield return new ValidationResult("ReleasedByStaffId must be a non-empty UUID.", [nameof(ReleasedByStaffId)]);
    }
}

public sealed record ServiceInvoiceDto(
    Guid InvoiceId,
    Guid RepairTicketId,
    Guid ClientId,
    string BuyerTaxId,
    decimal TotalAmount,
    decimal StorageFeeAmount,
    string Currency,
    InvoiceStatus Status,
    bool IsPaid,
    DateTimeOffset IssuedAtUtc,
    DateTimeOffset? PaidAtUtc,
    DateTimeOffset? HandedOverAtUtc);

public sealed record PaymentConfirmationDto(
    Guid PaymentId,
    Guid InvoiceId,
    bool Authorized,
    InvoiceStatus Status,
    string? GatewayReference,
    string? FailureCode,
    DateTimeOffset ProcessedAtUtc);
