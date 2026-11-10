using Adapter;
using Microsoft.Extensions.Logging.Abstractions;
using Tests.Fakes;

namespace Tests;

/// <summary>
/// Who sent a command (behavioralstate/spec#149): the edge's SenderId and SenderKind ride on the payload, which no schema
/// declares, and every event the command appends records them in its metadata as sender-id and sender-kind.
/// </summary>
public class SenderTests
{
    private static readonly DateTime At = new(2026, 10, 28, 10, 0, 0, DateTimeKind.Utc);

    private InMemoryDomainRepository _repo = null!;
    private Worker _sut = null!;

    [SetUp]
    public void Setup()
    {
        _repo = new InMemoryDomainRepository();
        _sut = new Worker(_repo, new WorkerOptions { UtcNow = () => At }, NullLogger.Instance, SchemaCatalogue.FromDirectory());
    }

    private List<Evento.Event> Events => _repo.EventStore.Values.SelectMany(e => e).ToList();

    [Test]
    public void The_sender_on_the_payload_passes_the_schema_and_every_event_of_the_command_carries_it_in_its_metadata()
    {
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual.json",
            new Dictionary<string, dynamic?> { ["SenderId"] = "CORR-PORT-001", ["SenderKind"] = "person" }, At));
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/generate-api-key.json",
            new Dictionary<string, dynamic?> { ["SenderId"] = "CORR-PORT-001", ["SenderKind"] = "agent" }, At.AddMinutes(1)));

        Assert.That(Events, Has.Count.GreaterThanOrEqualTo(2));
        Assert.That(Events.Select(e => (e.Metadata[Sender.IdKey], e.Metadata[Sender.KindKey])),
            Is.EqualTo(new[] { ("CORR-PORT-001", "person") }.Concat(Enumerable.Repeat(("CORR-PORT-001", "agent"), Events.Count - 1))));
    }

    [Test]
    public void An_agents_command_records_the_key_it_was_sent_with_and_a_key_on_another_sender_is_refused()
    {
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual.json",
            new Dictionary<string, dynamic?> { ["SenderId"] = "CORR-PORT-001", ["SenderKind"] = "agent", ["SenderKey"] = "k-2", ["SenderKeyLabel"] = "ci runner" }, At));
        Assert.That(Events.Select(e => (e.Metadata[Sender.KeyKey], e.Metadata[Sender.KeyLabelKey])), Is.All.EqualTo(("k-2", "ci runner")), "spec#311");

        var before = Events.Count;
        var refused = Assert.Throws<ArgumentException>(() => _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/generate-api-key.json",
            new Dictionary<string, dynamic?> { ["SenderId"] = "CORR-PORT-001", ["SenderKind"] = "person", ["SenderKey"] = "k-2", ["SenderKeyLabel"] = "ci runner" }, At.AddMinutes(1))))!;
        Assert.That(refused.Message, Does.Contain("SenderKey"));
        Assert.That(Events, Has.Count.EqualTo(before));
    }

    [Test]
    public void A_command_that_names_no_sender_records_none()
    {
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual.json", [], At));

        Assert.That(Events.Single().Metadata.Keys, Has.None.EqualTo(Sender.IdKey).And.None.EqualTo(Sender.KindKey));
    }

    [TestCase("CORR-PORT-001", "root", "SenderKind")]
    [TestCase("CORR-PORT-001", "Person", "SenderKind")]
    [TestCase("CORR-PORT-001", null, "SenderKind")]
    [TestCase(null, "person", "SenderId")]
    [TestCase(" ", "person", "SenderId")]
    [TestCase(123, "person", "SenderId")]
    [TestCase(Sender.IdMaxLength + 1, "person", "SenderId")]
    public void A_sender_the_edge_never_writes_is_refused_by_its_field_and_appends_nothing(object? id, string? kind, string field)
    {
        var request = Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual.json",
            new Dictionary<string, dynamic?> { ["SenderId"] = id is Sender.IdMaxLength + 1 ? new string('a', Sender.IdMaxLength + 1) : id, ["SenderKind"] = kind }, At);

        var refused = Assert.Throws<ArgumentException>(() => _sut.Process(request))!;
        Assert.That(refused.Message, Does.Contain(field));
        Assert.That(Events, Is.Empty);
    }
}
