using PrinterRepair.BAH.Domain.Exceptions;

namespace PrinterRepair.BAH.Application.Exceptions;

public sealed class IdempotencyConflictException : DomainException
{
    public IdempotencyConflictException(Guid idempotencyKey)
        : base(
            "idempotency.payload_mismatch",
            $"Idempotency-Key '{idempotencyKey}' was already used with different request parameters.")
    {
    }
}
