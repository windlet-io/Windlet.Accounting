using Adapter;
using Domain.Events;
using Microsoft.Extensions.Logging.Abstractions;
using Tests.Fakes;

namespace Tests;

/// <summary>
/// An account's cash through the Worker (behavioralstate/spec#203): one stream on the tenant's id, every change of money one fact, each
/// taken once by what it is for. Assertions read the EVENTS the repository stored and what a following command appends, never a field.
/// </summary>
public class FundingTests
{
    private const string Tenant = "CORR-PORT-001";
    private const string AdminId = "9a1b2c3d-0000-4000-8000-00000000ad01";
    private static readonly DateTime GrantedAt = new(2026, 11, 1, 10, 0, 0, DateTimeKind.Utc);

    private Worker _sut = null!;
    private InMemoryDomainRepository _repo = null!;

    [SetUp]
    public void Setup()
    {
        _repo = new InMemoryDomainRepository();
        _sut = new Worker(_repo, new WorkerOptions { UtcNow = () => GrantedAt }, NullLogger.Instance, SchemaCatalogue.FromDirectory());
    }

    private void Grant(string? grantId = null, long? amount = null, string? reason = null, DateTime? at = null, Worker? worker = null)
    {
        var edits = new Dictionary<string, dynamic?>();
        if (grantId is not null) edits["GrantId"] = grantId;
        if (amount is not null) edits["Amount"] = amount;
        if (reason is not null) edits["Reason"] = reason;
        (worker ?? _sut).Process(Helpers.BuildCloudRequest("./PayloadSamples/grant-cash.json", edits, at ?? GrantedAt));
    }

    private List<CashGrantedV1> Events =>
        _repo.EventStore.TryGetValue(Tenant, out var e) ? e.OfType<CashGrantedV1>().ToList() : [];

    private List<T> Facts<T>() => _repo.EventStore.TryGetValue(Tenant, out var e) ? e.OfType<T>().ToList() : [];

    private void Bought(string paymentRef = "pay_1", long amount = 50_000_000, Worker? worker = null, Dictionary<string, dynamic?>? edits = null)
    {
        var all = new Dictionary<string, dynamic?> { ["PaymentRef"] = paymentRef, ["Amount"] = amount };
        foreach (var (k, v) in edits ?? []) all[k] = v;
        (worker ?? _sut).Process(Helpers.BuildCloudRequest("./PayloadSamples/record-cash-bought.json", all, GrantedAt));
    }

    private void TakenBack(string reference = "re_1", long amount = 20_000_000, string paymentRef = "pay_1", Worker? worker = null, string? reason = null)
    {
        var edits = new Dictionary<string, dynamic?> { ["Ref"] = reference, ["Amount"] = amount, ["PaymentRef"] = paymentRef };
        if (reason is not null) edits["Reason"] = reason;
        (worker ?? _sut).Process(Helpers.BuildCloudRequest("./PayloadSamples/record-cash-taken-back.json", edits, GrantedAt));
    }

    private void Restored(string reference = "re_1", long amount = 20_000_000, Worker? worker = null) =>
        (worker ?? _sut).Process(Helpers.BuildCloudRequest("./PayloadSamples/record-cash-restored.json", new Dictionary<string, dynamic?> { ["Ref"] = reference, ["Amount"] = amount }, GrantedAt));

    private void Drawn(string reference = "ord_1", long amount = 1_250_000, Worker? worker = null, Dictionary<string, dynamic?>? edits = null)
    {
        var all = new Dictionary<string, dynamic?> { ["Ref"] = reference, ["Amount"] = amount };
        foreach (var (k, v) in edits ?? []) all[k] = v;
        (worker ?? _sut).Process(Helpers.BuildCloudRequest("./PayloadSamples/draw-cash.json", all, GrantedAt));
    }

    private sealed class FakePayments : Domain.Services.IPaymentProvider
    {
        public List<Domain.Services.PaymentRefund> Asked { get; } = [];
        public void Refund(Domain.Services.PaymentRefund refund) => Asked.Add(refund);
    }

    private (Worker Worker, FakePayments Payments) WithPayments()
    {
        var payments = new FakePayments();
        return (new Worker(_repo, new WorkerOptions { UtcNow = () => GrantedAt, Payments = payments }, NullLogger.Instance, SchemaCatalogue.FromDirectory()), payments);
    }

    private static void AskRefund(Worker worker, long? amount = 20_000_000, string paymentRef = "pay_1", string refundId = "refund-1")
    {
        var edits = new Dictionary<string, dynamic?> { ["Amount"] = amount, ["PaymentRef"] = paymentRef, ["RefundId"] = refundId };
        worker.Process(Helpers.BuildCloudRequest("./PayloadSamples/refund-cash.json", edits, GrantedAt));
    }

    [Test]
    public void A_grant_is_one_fact_on_the_tenants_stream_its_administrator_the_sender_in_its_metadata()
    {
        Grant();

        var evt = Events.Single();
        Assert.Multiple(() =>
        {
            Assert.That((evt.GrantId, evt.Amount, evt.Reason, evt.At), Is.EqualTo(("beta-credit-1", 25000000L, "beta credit", GrantedAt)));
            Assert.That((evt.Metadata[Sender.IdKey], evt.Metadata[Sender.KindKey]), Is.EqualTo((AdminId, "admin")));
            Assert.That((evt.Metadata["$correlationId"], evt.Metadata["tenant-id"]), Is.EqualTo((Tenant, Tenant)));
        });
    }

    [Test]
    public void The_same_grant_sent_twice_counts_once_at_whatever_amount_or_time_the_second_says()
    {
        Grant();
        Grant(at: GrantedAt.AddMinutes(1));
        Grant(amount: 1, at: GrantedAt.AddMinutes(2));

        Assert.That(Events.Select(e => e.Amount), Is.EqualTo(new[] { 25000000L }));
    }

    [Test]
    public void Another_grant_is_another_fact_even_stamped_before_the_first()
    {
        Grant(at: GrantedAt.AddMinutes(5));
        Grant("beta-credit-2", 1000000, at: GrantedAt.AddMinutes(1));

        Assert.That(Events.Select(e => e.GrantId), Is.EqualTo(new[] { "beta-credit-1", "beta-credit-2" }));
    }

    [Test]
    public void A_grant_that_names_no_sender_is_no_fact_since_cash_has_someone_who_gave_it()
    {
        var request = Helpers.BuildCloudRequest("./PayloadSamples/grant-cash.json", GrantedAt);
        var data = System.Text.Json.Nodes.JsonNode.Parse(request.Data.ToString()!)!.AsObject();
        data.Remove(Sender.IdField);
        data.Remove(Sender.KindField);
        request.Data = data.ToJsonString();

        _sut.Process(request);

        Assert.That(Events, Is.Empty);
    }

    [Test]
    public void The_schema_refuses_an_amount_a_grant_id_or_a_reason_it_cannot_take_by_name()
    {
        Assert.Multiple(() =>
        {
            foreach (var amount in new long[] { 0, -1, 1_000_000_000_001 })
                Assert.That(Assert.Throws<ArgumentException>(() => Grant(amount: amount))!.Message, Does.Contain("Amount"), $"{amount}");
            foreach (var id in new[] { " ", "with space", "-first", "two\nlines", "two\n", new string('a', 65) })
                Assert.That(Assert.Throws<ArgumentException>(() => Grant(id))!.Message, Does.Contain("GrantId"), id);
            Assert.That(Assert.Throws<ArgumentException>(() => Grant(reason: "   "))!.Message, Does.Contain("Reason"));
        });
        Assert.That(Events, Is.Empty);
    }

    [Test]
    public void Behind_the_schema_the_aggregate_drops_what_it_cannot_take_silently()
    {
        var bare = new Worker(_repo, new WorkerOptions { UtcNow = () => GrantedAt }, NullLogger.Instance);

        Grant(amount: 0, worker: bare);
        Grant(amount: 1_000_000_000_001, worker: bare);
        Grant("with space", worker: bare);
        Grant("two\n", worker: bare);
        Grant(reason: " ", worker: bare);

        Assert.That(Events, Is.Empty);
    }

    [Test]
    public void A_payment_the_provider_confirmed_is_one_fact_with_its_references_taken_once_by_its_payment_ref()
    {
        Bought();
        Bought();
        Bought(amount: 1);

        var evt = Facts<CashBoughtV1>().Single();
        Assert.Multiple(() =>
        {
            Assert.That((evt.PaymentRef, evt.Amount, evt.Currency, evt.Kind, evt.CustomerRef, evt.InvoiceRef), Is.EqualTo(("pay_1", 50_000_000L, "EUR", "top-up", "cus_1", (string?)"in_1")));
            Assert.That((evt.BoughtBy, evt.At), Is.EqualTo(("9a1b2c3d-0000-4000-8000-00000000aa01", new DateTime(2026, 11, 1, 9, 59, 58, DateTimeKind.Utc))));
            Assert.That((evt.Metadata[Sender.IdKey], evt.Metadata[Sender.KindKey]), Is.EqualTo(("payment-webhook", "system")));
            Assert.That(evt.Metadata["$correlationId"], Is.EqualTo(Tenant));
        });
    }

    [Test]
    public void A_refund_or_a_dispute_takes_cash_back_once_per_ref_and_a_restoration_once_only_what_was_taken()
    {
        Bought();
        TakenBack("dp_1");
        TakenBack("dp_1");
        Restored("dp_1");
        Restored("dp_1");
        Restored("dp_never");
        TakenBack("re_2", 1_000_000);
        Restored("re_2", 2_000_000);

        Assert.Multiple(() =>
        {
            Assert.That(Facts<CashTakenBackV1>().Select(e => (e.Ref, e.PaymentRef, e.Amount)), Is.EqualTo(new[] { ("dp_1", "pay_1", 20_000_000L), ("re_2", "pay_1", 1_000_000L) }));
            Assert.That(Facts<CashRestoredV1>().Select(e => (e.Ref, e.Amount)), Is.EqualTo(new[] { ("dp_1", 20_000_000L) }), "never more than was taken, nor what was not");
        });
    }

    [Test]
    public void Money_taken_back_is_taken_whatever_the_order_the_provider_tells_it_and_can_leave_more_than_the_account_holds()
    {
        TakenBack("re_1", 80_000_000);

        Assert.That(Facts<CashTakenBackV1>().Single().Amount, Is.EqualTo(80_000_000));
    }

    [Test]
    public void An_orders_draw_is_one_fact_with_every_field_its_process_manager_the_sender_on_a_stream_it_starts()
    {
        Drawn();

        var evt = (CashDrawnV1)_repo.EventStore[Tenant].Single();
        Assert.Multiple(() =>
        {
            Assert.That((evt.Ref, evt.Kind, evt.Amount, evt.Currency, evt.At), Is.EqualTo(("ord_1", "compute", 1_250_000L, "EUR", new DateTime(2026, 11, 1, 9, 58, 0, DateTimeKind.Utc))));
            Assert.That((evt.Metadata[Sender.IdKey], evt.Metadata[Sender.KindKey]), Is.EqualTo(("system:funding-pm", "system")));
            Assert.That((evt.Metadata["$correlationId"], evt.Metadata["tenant-id"]), Is.EqualTo((Tenant, Tenant)));
        });
    }

    [Test]
    public void The_same_order_drawn_twice_draws_once_at_whatever_amount_the_second_says()
    {
        Drawn();
        Drawn();
        Drawn(amount: 1);
        Drawn("ord_2", 500_000);

        Assert.That(Facts<CashDrawnV1>().Select(e => (e.Ref, e.Amount)), Is.EqualTo(new[] { ("ord_1", 1_250_000L), ("ord_2", 500_000L) }));
    }

    [Test]
    public void A_draw_reads_no_balance_and_is_taken_past_what_the_account_holds()
    {
        Grant(amount: 1_000_000);
        Drawn(amount: 1_000_000_000_000);

        Assert.That(Facts<CashDrawnV1>().Single().Amount, Is.EqualTo(1_000_000_000_000));
    }

    [Test]
    public void A_draw_is_taken_on_a_closed_account_since_the_order_ran_before_it_closed()
    {
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual.json"));
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/close-account.json", [], GrantedAt.AddMinutes(-1)));

        Drawn();

        Assert.That(_repo.EventStore[Tenant].Select(e => e.GetType().Name).TakeLast(2), Is.EqualTo(new[] { nameof(AccountClosedV1), nameof(CashDrawnV1) }));
    }

    [Test]
    public void Behind_the_schema_the_aggregate_drops_a_draw_it_cannot_take_silently()
    {
        var bare = new Worker(_repo, new WorkerOptions { UtcNow = () => GrantedAt }, NullLogger.Instance);

        Drawn("with space", worker: bare);
        Drawn("two\n", worker: bare);
        Drawn("ord_2", 0, worker: bare);
        Drawn("ord_3", -1, worker: bare);
        Drawn("ord_4", 1_000_000_000_001, worker: bare);
        Drawn("ord_5", worker: bare, edits: new() { ["Kind"] = "storage" });
        Drawn("ord_6", worker: bare, edits: new() { ["Currency"] = "eur" });
        Drawn("ord_7", worker: bare, edits: new() { ["At"] = "1970-01-01T00:00:00Z" });

        Assert.That(_repo.EventStore, Is.Empty);
    }

    [Test]
    public void Behind_the_schema_the_aggregate_drops_a_money_fact_it_cannot_take_silently()
    {
        var bare = new Worker(_repo, new WorkerOptions { UtcNow = () => GrantedAt }, NullLogger.Instance);

        Bought(amount: 0, worker: bare);
        Bought(amount: 1_000_000_000_001, worker: bare);
        Bought("with space", worker: bare);
        Bought("pay_2", worker: bare, edits: new() { ["Currency"] = "eur" });
        Bought("pay_3", worker: bare, edits: new() { ["Kind"] = "gift" });
        Bought("pay_4", worker: bare, edits: new() { ["BoughtBy"] = " " });
        Bought("pay_5", worker: bare, edits: new() { ["CustomerRef"] = "" });
        TakenBack(amount: 0, worker: bare);
        TakenBack("with space", worker: bare);
        TakenBack(reason: " ", worker: bare);
        Restored(amount: 0, worker: bare);

        Assert.That(_repo.EventStore, Is.Empty);
    }

    [Test]
    public void The_schema_refuses_a_money_fact_by_name()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Assert.Throws<ArgumentException>(() => Bought(amount: 0))!.Message, Does.Contain("Amount"));
            Assert.That(Assert.Throws<ArgumentException>(() => Bought("two\n"))!.Message, Does.Contain("PaymentRef"));
            Assert.That(Assert.Throws<ArgumentException>(() => Bought(edits: new() { ["Kind"] = "gift" }))!.Message, Does.Contain("Kind"));
            Assert.That(Assert.Throws<ArgumentException>(() => TakenBack(amount: 0))!.Message, Does.Contain("Amount"));
            Assert.That(Assert.Throws<ArgumentException>(() => Restored(amount: 0))!.Message, Does.Contain("Amount"));
            Assert.That(Assert.Throws<ArgumentException>(() => Drawn(amount: 0))!.Message, Does.Contain("Amount"));
            Assert.That(Assert.Throws<ArgumentException>(() => Drawn("two\n"))!.Message, Does.Contain("Ref"));
            Assert.That(Assert.Throws<ArgumentException>(() => Drawn(edits: new() { ["Kind"] = "storage" }))!.Message, Does.Contain("Kind"));
            Assert.That(Assert.Throws<ArgumentException>(() => Drawn(edits: new() { ["Currency"] = "eur" }))!.Message, Does.Contain("Currency"));
        });
        Assert.That(_repo.EventStore, Is.Empty);
    }

    [Test]
    public void A_refund_asks_the_provider_for_what_the_payment_still_holds_and_appends_nothing()
    {
        var (worker, payments) = WithPayments();
        Bought();

        AskRefund(worker, 20_000_000);

        var asked = payments.Asked.Single();
        Assert.Multiple(() =>
        {
            Assert.That((asked.TenantId, asked.PaymentRef, asked.Amount, asked.RefundId, asked.Reason), Is.EqualTo((Tenant, "pay_1", (long?)20_000_000, "refund-1", "refunded on request")));
            Assert.That(_repo.EventStore[Tenant], Has.Count.EqualTo(1), "only the purchase: the webhook records what left");
        });
    }

    [Test]
    public void A_part_restored_gives_back_only_that_part_and_once()
    {
        var (worker, payments) = WithPayments();
        Bought();
        TakenBack("dp_1", 30_000_000);
        Restored("dp_1", 10_000_000);
        Restored("dp_1", 10_000_000);

        AskRefund(worker, 30_010_000);
        Assert.That(payments.Asked, Is.Empty, "30 of 50 left, 10 of it back: 30 is what the payment still holds");
        AskRefund(worker, 30_000_000);
        Assert.Multiple(() =>
        {
            Assert.That(payments.Asked.Single().Amount, Is.EqualTo(30_000_000));
            Assert.That(Facts<CashRestoredV1>(), Has.Count.EqualTo(1));
        });
    }

    [Test]
    public void A_refund_of_less_than_a_whole_cent_is_not_asked()
    {
        var (worker, payments) = WithPayments();
        Bought();

        AskRefund(worker, 14_999);

        Assert.That(payments.Asked, Is.Empty);
    }

    [Test]
    public void A_refund_never_asks_past_what_the_payment_holds_and_a_restored_dispute_gives_it_back()
    {
        var (worker, payments) = WithPayments();
        Bought();
        TakenBack("dp_1", 50_000_000);

        AskRefund(worker, 10_000);
        AskRefund(worker, null);
        Assert.That(payments.Asked, Is.Empty);

        Restored("dp_1", 50_000_000);
        AskRefund(worker, 50_010_000);
        Assert.That(payments.Asked, Is.Empty);
        AskRefund(worker, null);
        Assert.That(payments.Asked.Single().Amount, Is.Null, "all that is left");
    }

    [Test]
    public void Granted_cash_or_a_payment_it_never_bought_is_never_refunded_and_an_account_with_no_cash_asks_nothing()
    {
        var (worker, payments) = WithPayments();
        AskRefund(worker);
        Grant();
        AskRefund(worker, paymentRef: "beta-credit-1");
        AskRefund(worker, paymentRef: "pay_other");

        Assert.That(payments.Asked, Is.Empty);
    }

    [Test]
    public void Without_the_providers_key_a_refund_asks_nothing_and_acknowledges()
    {
        Bought();
        AskRefund(_sut);
        Assert.That(_repo.EventStore[Tenant], Has.Count.EqualTo(1));
    }

    [Test]
    public void The_money_facts_share_the_grants_stream_and_a_replay_keeps_each_ref_taken()
    {
        Grant();
        Bought();
        TakenBack();
        Drawn();
        Bought();
        TakenBack();
        Drawn();
        Grant();

        Assert.That(_repo.EventStore[Tenant].Select(e => e.GetType().Name), Is.EqualTo(new[] { nameof(CashGrantedV1), nameof(CashBoughtV1), nameof(CashTakenBackV1), nameof(CashDrawnV1) }));
    }

    [TestCase(20_000_000, 5000L, 6000L, ExpectedResult = 2400L)]
    [TestCase(50_000_000, 5000L, 6000L, ExpectedResult = 6000L)]
    [TestCase(50_000_000, 5000L, 5000L, ExpectedResult = 5000L)]
    [TestCase(13_300_000, 5000L, 6150L, ExpectedResult = 1636L)]
    public long? A_refund_of_cash_is_its_share_of_what_was_charged_tax_included(long cash, long subtotal, long total) => global::Host.StripePaymentProvider.Gross(cash, subtotal, total);

    [Test]
    public void A_charge_of_no_known_amounts_refunds_whatever_it_can_rather_than_a_guess() =>
        Assert.That(global::Host.StripePaymentProvider.Gross(1_000_000, null, 5000), Is.Null);
}
