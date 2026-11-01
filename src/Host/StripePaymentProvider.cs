using Domain.Services;
using Microsoft.Extensions.Logging;
using Stripe;
using Stripe.Checkout;

namespace Host;

/// <summary>
/// The payment provider: Stripe, on a restricted key that reads Checkout Sessions and writes Refunds. A payment is known by its Checkout Session; the
/// refund goes against the session's payment, in the charge's own terms: the cash asked for is before tax, so the tax that came with it goes back too.
/// The refund's id is Stripe's idempotency key and is on the refund itself, so a command sent again never refunds twice, even after the key has expired; a
/// refund Stripe failed or cancelled holds its id no longer, and the next ask takes a key of its own, since the old key would only replay the dead refund. A
/// failure is logged and recorded nowhere: the fact comes from the webhook alone. The only file of this component that names the provider.
/// </summary>
public sealed class StripePaymentProvider(IStripeClient client, ILogger<StripePaymentProvider> logger) : IPaymentProvider
{
    private const long MillionthsPerCent = 10_000;
    private const string RefundKey = "windlet_refund";

    public void Refund(PaymentRefund refund)
    {
        try
        {
            var session = new SessionService(client).Get(refund.PaymentRef);
            if (session.PaymentIntentId is not { Length: > 0 } payment)
            {
                logger.LogError("Refund {Refund}: its payment holds no charge to refund", refund.RefundId);
                return;
            }
            long? cents = null;
            if (refund.Amount is { } cash && (cents = Gross(cash, session.AmountSubtotal, session.AmountTotal)) is null or <= 0)
            {
                // Never let a part asked for become the whole: no amount on a refund means all of it.
                logger.LogError("Refund {Refund}: its payment holds no amounts to take a part of", refund.RefundId);
                return;
            }
            var refunds = new RefundService(client);
            var asked = refunds.ListAutoPaging(new RefundListOptions { PaymentIntent = payment, Limit = 100 }).Where(r => r.Metadata?.GetValueOrDefault(RefundKey) == refund.RefundId).ToList();
            if (asked.Any(r => r.Status is not ("failed" or "canceled")))
            {
                logger.LogInformation("Refund {Refund} was already asked of the payment provider", refund.RefundId);
                return;
            }
            var created = refunds.Create(new RefundCreateOptions
            {
                PaymentIntent = payment,
                Amount = cents,
                Reason = RefundReasons.RequestedByCustomer,
                Metadata = new Dictionary<string, string> { [RefundKey] = refund.RefundId, ["reason"] = refund.Reason }
            }, new RequestOptions { IdempotencyKey = $"refund-cash-{refund.TenantId}-{refund.RefundId}{(asked.Count > 0 ? $"-{asked.Count}" : "")}" });
            logger.LogInformation("Refund {Refund} asked of the payment provider: {Status}", refund.RefundId, created.Status);
        }
        catch (StripeException ex)
        {
            logger.LogError("Refund {Refund} not asked: the payment provider answered HTTP {Status}, {Code}", refund.RefundId, (int)ex.HttpStatusCode, ex.StripeError?.Code ?? ex.StripeError?.Type ?? "no code");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            logger.LogError("Refund {Refund} not asked: the payment provider is unreachable: {Error}", refund.RefundId, ex.GetBaseException().Message);
        }
    }

    /// <summary>The cents a charge gives back for this cash: its share of what was paid, tax included, to the nearest cent.</summary>
    public static long? Gross(long cash, long? subtotal, long? total)
    {
        if (subtotal is not > 0 || total is not > 0) return null;
        return (long)Math.Round((decimal)cash / MillionthsPerCent * total.Value / subtotal.Value, MidpointRounding.AwayFromZero);
    }
}
