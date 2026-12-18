using PrinterRepair.BAH.Application.Ports;
using PrinterRepair.BAH.Domain.ValueObjects;

namespace PrinterRepair.BAH.Infrastructure.Gateways;

internal sealed class SimulatedStripeGatewayAdapter : IPaymentGatewayPort
{
    public Task<GatewayChargeResult> ChargeAsync(
        Money money,
        string paymentMethodToken,
        CancellationToken cancellationToken = default)
    {
        if (paymentMethodToken.StartsWith("tok_declined_", StringComparison.OrdinalIgnoreCase))
        {
            return Task.FromResult(new GatewayChargeResult(
                IsApproved: false,
                TransactionId: null,
                DeclineCode: "bah.insufficient_funds"));
        }

        return Task.FromResult(new GatewayChargeResult(
            IsApproved: true,
            TransactionId: $"pi_{Guid.NewGuid():N}",
            DeclineCode: null));
    }
}
