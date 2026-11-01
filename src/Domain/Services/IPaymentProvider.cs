namespace Domain.Services;

/// <summary>A refund the platform asks for: the payment, the cash in whole millionths before tax (null for all that is left of it), and the id a repeat of the ask is known by.</summary>
public sealed record PaymentRefund(string TenantId, string PaymentRef, long? Amount, string RefundId, string Reason);

/// <summary>
/// The payment provider, as this component calls it (behavioralstate/spec#203): passed to the handler, never kept on an aggregate. A failure is the
/// adapter's to log: nothing is recorded for a refund until the provider's webhook tells it, and an administrator asks again under the same id.
/// </summary>
public interface IPaymentProvider
{
    void Refund(PaymentRefund refund);
}
