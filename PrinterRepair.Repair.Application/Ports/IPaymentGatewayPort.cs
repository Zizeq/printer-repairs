using PrinterRepair.BAH.Domain.ValueObjects;

namespace PrinterRepair.BAH.Application.Ports;

public sealed record GatewayChargeResult(bool IsApproved, string? TransactionId, string? DeclineCode);

public interface IPaymentGatewayPort
{
    Task<GatewayChargeResult> ChargeAsync(
        Money money,
        string paymentMethodToken,
        CancellationToken cancellationToken = default);
}
