using Domain.Services;
using Host;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using Stripe;
using System.Net;
using System.Text;

namespace Tests;

/// <summary>The adapter on a fake wire: what it asks the provider for a refund, and that a part asked for never becomes the whole.</summary>
[TestFixture]
public class StripePaymentProviderTests
{
    private const string Session = "cs_test_1";

    private sealed class Wire(string sessionJson, HttpStatusCode refundStatus = HttpStatusCode.OK, string refundsListed = "", string refundsOnNextPage = "") : HttpMessageHandler
    {
        public List<(HttpMethod Method, string Path, string Body, string? IdempotencyKey)> Asked { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(token);
            Asked.Add((request.Method, request.RequestUri!.AbsolutePath, WebUtility.UrlDecode(body), request.Headers.TryGetValues("Idempotency-Key", out var keys) ? keys.Single() : null));
            if (request.Method == HttpMethod.Get && request.RequestUri.AbsolutePath == "/v1/refunds")
            {
                var later = request.RequestUri.Query.Contains("starting_after");
                var page = $$"""{"object":"list","has_more":{{(!later && refundsOnNextPage.Length > 0 ? "true" : "false")}},"data":[{{(later ? refundsOnNextPage : refundsListed)}}]}""";
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(page, Encoding.UTF8, "application/json") };
            }
            var isSession = request.RequestUri.AbsolutePath.Contains("/checkout/sessions/");
            var json = isSession ? sessionJson : refundStatus == HttpStatusCode.OK ? """{"id":"re_1","object":"refund","status":"pending"}""" : """{"error":{"type":"invalid_request_error","code":"charge_already_refunded"}}""";
            return new HttpResponseMessage(isSession ? HttpStatusCode.OK : refundStatus) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }
    }

    private static string SessionJson(string? paymentIntent = "pi_1", long? subtotal = 5000, long? total = 6100) =>
        $$"""{"id":"{{Session}}","object":"checkout.session","payment_intent":{{(paymentIntent is null ? "null" : $"\"{paymentIntent}\"")}},"amount_subtotal":{{(subtotal is null ? "null" : subtotal)}},"amount_total":{{(total is null ? "null" : total)}}}""";

    private static (StripePaymentProvider Provider, Wire Wire) Provider(string sessionJson, HttpStatusCode refundStatus = HttpStatusCode.OK, string refundsListed = "", string refundsOnNextPage = "")
    {
        var wire = new Wire(sessionJson, refundStatus, refundsListed, refundsOnNextPage);
        var client = new StripeClient("rk_test_fake", httpClient: new SystemNetHttpClient(new HttpClient(wire)));
        return (new StripePaymentProvider(client, NullLogger<StripePaymentProvider>.Instance), wire);
    }

    private static PaymentRefund Ask(long? amount) => new("tenant-1", Session, amount, "r-1", "asked for by the customer");

    [Test]
    public void A_part_is_asked_as_its_share_of_what_was_paid_tax_included_and_keyed_by_the_refunds_id()
    {
        var (provider, wire) = Provider(SessionJson());

        provider.Refund(Ask(10_000_000));

        var refund = wire.Asked.Single(a => a.Method == HttpMethod.Post);
        Assert.Multiple(() =>
        {
            Assert.That(refund.Path, Is.EqualTo("/v1/refunds"));
            Assert.That(refund.Body, Does.Contain("amount=1220"), "ten euro of cash on a charge that was 22% on top");
            Assert.That(refund.Body, Does.Contain("payment_intent=pi_1"));
            Assert.That(refund.Body, Does.Contain("metadata[windlet_refund]=r-1"));
            Assert.That(refund.IdempotencyKey, Is.EqualTo("refund-cash-tenant-1-r-1"));
        });
    }

    [Test]
    public void A_refund_id_already_on_a_refund_of_the_payment_is_not_asked_again_though_its_key_has_expired()
    {
        var (provider, wire) = Provider(SessionJson(), refundsListed: """{"id":"re_0","object":"refund","metadata":{"windlet_refund":"r-1"}}""");

        provider.Refund(Ask(10_000_000));

        Assert.That(wire.Asked.Where(a => a.Method == HttpMethod.Post), Is.Empty);
    }

    [Test]
    public void A_refund_id_on_a_later_page_of_the_payments_refunds_is_not_asked_again()
    {
        var (provider, wire) = Provider(SessionJson(),
            refundsListed: """{"id":"re_1","object":"refund","status":"succeeded","metadata":{"windlet_refund":"r-0"}}""",
            refundsOnNextPage: """{"id":"re_0","object":"refund","status":"succeeded","metadata":{"windlet_refund":"r-1"}}""");

        provider.Refund(Ask(10_000_000));

        Assert.That(wire.Asked.Where(a => a.Method == HttpMethod.Post), Is.Empty);
    }

    [TestCase("failed")]
    [TestCase("canceled")]
    public void A_refund_id_whose_refund_the_provider_gave_up_on_is_asked_again(string status)
    {
        var (provider, wire) = Provider(SessionJson(), refundsListed: $$$"""{"id":"re_0","object":"refund","status":"{{{status}}}","metadata":{"windlet_refund":"r-1"}}""");

        provider.Refund(Ask(10_000_000));

        // Under a key of its own: the first ask's key would have Stripe replay the dead refund and create nothing.
        Assert.That(wire.Asked.Single(a => a.Method == HttpMethod.Post).IdempotencyKey, Is.EqualTo("refund-cash-tenant-1-r-1-1"));
    }

    [Test]
    public void Another_refund_id_on_the_same_payment_is_asked()
    {
        var (provider, wire) = Provider(SessionJson(), refundsListed: """{"id":"re_0","object":"refund","metadata":{"windlet_refund":"r-0"}}""");

        provider.Refund(Ask(10_000_000));

        Assert.That(wire.Asked.Where(a => a.Method == HttpMethod.Post).Count(), Is.EqualTo(1));
    }

    [Test]
    public void Cash_too_small_to_be_a_cent_is_not_asked_rather_than_asking_nothing()
    {
        var (provider, wire) = Provider(SessionJson());

        provider.Refund(Ask(4_000));

        Assert.That(wire.Asked.Where(a => a.Method == HttpMethod.Post), Is.Empty);
    }

    [Test]
    public void No_amount_asks_for_all_of_it()
    {
        var (provider, wire) = Provider(SessionJson());

        provider.Refund(Ask(null));

        Assert.That(wire.Asked.Single(a => a.Method == HttpMethod.Post).Body, Does.Not.Contain("amount="));
    }

    [TestCase(null, 6100L)]
    [TestCase(5000L, null)]
    [TestCase(0L, 0L)]
    public void A_part_of_a_payment_that_holds_no_amounts_is_not_asked_rather_than_becoming_the_whole(long? subtotal, long? total)
    {
        var (provider, wire) = Provider(SessionJson(subtotal: subtotal, total: total));

        provider.Refund(Ask(10_000_000));

        Assert.That(wire.Asked.Where(a => a.Method == HttpMethod.Post), Is.Empty);
    }

    [Test]
    public void A_payment_holding_no_charge_is_not_asked()
    {
        var (provider, wire) = Provider(SessionJson(paymentIntent: null));

        provider.Refund(Ask(null));

        Assert.That(wire.Asked.Where(a => a.Method == HttpMethod.Post), Is.Empty);
    }

    [Test]
    public void The_providers_refusal_is_logged_not_thrown_so_the_command_is_not_retried_for_ever()
    {
        var (provider, _) = Provider(SessionJson(), HttpStatusCode.BadRequest);

        Assert.DoesNotThrow(() => provider.Refund(Ask(null)));
    }
}
