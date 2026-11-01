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
        _repo.EventStore.TryGetValue(Tenant, out var e) ? e.Cast<CashGrantedV1>().ToList() : [];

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
}
