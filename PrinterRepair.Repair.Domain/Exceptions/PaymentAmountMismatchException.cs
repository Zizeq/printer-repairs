namespace PrinterRepair.BAH.Domain.Exceptions;

public sealed class PaymentAmountMismatchException : DomainException
{
    public PaymentAmountMismatchException(decimal expectedAmount, decimal actualAmount)
        : base(
            "bah.payment_amount_mismatch",
            $"Payment amount '{actualAmount:F2}' does not match outstanding invoice total '{expectedAmount:F2}'.")
    {
    }
}
