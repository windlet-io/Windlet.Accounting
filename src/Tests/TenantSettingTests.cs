using Adapter;
using Domain.Events;
using Microsoft.Extensions.Logging.Abstractions;
using Tests.Fakes;

namespace Tests;

/// <summary>
/// An account's own settings, set by its person or agent on its own lane (behavioralstate/spec#148 decision 9; spec#134's
/// automatic node upgrades first): a fact on the account's stream, each setting its own timeline. Assertions read the EVENTS
/// the repository stored.
/// </summary>
public class TenantSettingTests
{
    private const string TenantId = "CORR-PORT-001";
    private static readonly DateTime OnboardedAt = new(2025, 5, 1, 10, 48, 50, 841, DateTimeKind.Utc);
    private static readonly DateTime SetAt = new(2025, 5, 1, 11, 0, 0, DateTimeKind.Utc);

    private Worker _sut = null!;
    private InMemoryDomainRepository _repo = null!;

    [SetUp]
    public void Setup()
    {
        _repo = new InMemoryDomainRepository();
        _sut = new Worker(_repo, new WorkerOptions { UtcNow = () => OnboardedAt }, NullLogger.Instance, SchemaCatalogue.FromDirectory());
    }

    private void Onboard() => _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual.json", [], OnboardedAt));

    private void Set(string? value = null, string? name = null, DateTime? at = null, Worker? worker = null)
    {
        var edits = new Dictionary<string, dynamic?>();
        if (value is not null) edits["Value"] = value;
        if (name is not null) edits["Name"] = name;
        (worker ?? _sut).Process(Helpers.BuildCloudRequest("./PayloadSamples/set-setting.json", edits, at ?? SetAt));
    }

    private List<TenantSettingSetV1> Events =>
        _repo.EventStore.TryGetValue(TenantId, out var e) ? e.OfType<TenantSettingSetV1>().ToList() : [];

    [Test]
    public void A_setting_set_is_one_fact_on_the_accounts_stream_its_sender_in_its_metadata()
    {
        Onboard();
        Set();

        var evt = Events.Single();
        Assert.Multiple(() =>
        {
            Assert.That(evt.Name, Is.EqualTo("node.upgrades"));
            Assert.That(evt.Value, Is.EqualTo("automatic"));
            Assert.That(evt.SetAt, Is.EqualTo(SetAt));
            Assert.That(evt.Metadata[Sender.IdKey], Is.EqualTo(TenantId));
            Assert.That(evt.Metadata[Sender.KindKey], Is.EqualTo("agent"));
        });
    }

    [Test]
    public void The_value_a_setting_already_holds_appends_nothing_and_a_new_one_appends_its_fact()
    {
        Onboard();
        Set();
        Set(at: SetAt.AddMinutes(1));
        Set("manual", at: SetAt.AddMinutes(2));

        Assert.That(Events.Select(e => e.Value), Is.EqualTo(new[] { "automatic", "manual" }));
    }

    [Test]
    public void A_command_stamped_at_or_before_the_settings_last_change_is_a_replay()
    {
        Onboard();
        Set();
        Set("manual", at: SetAt);
        Set("manual", at: SetAt.AddMinutes(-1));

        Assert.That(Events.Select(e => e.Value), Is.EqualTo(new[] { "automatic" }));
    }

    [Test]
    public void Each_setting_is_its_own_timeline()
    {
        Onboard();
        Set();
        Set("on", name: "jobs.other_setting", at: SetAt);

        Assert.That(Events.Select(e => e.Name), Is.EqualTo(new[] { "node.upgrades", "jobs.other_setting" }));
    }

    [Test]
    public void An_unknown_account_a_closed_one_or_an_unusable_name_takes_no_setting()
    {
        Set();
        Assert.That(Events, Is.Empty);

        Onboard();
        Assert.Throws<ArgumentException>(() => Set(name: "Not A Name"), "the schema refuses it by the field's name");
        var bare = new Worker(_repo, new WorkerOptions { UtcNow = () => OnboardedAt }, NullLogger.Instance);
        Set(name: "Not A Name", worker: bare);
        Set(name: "nodot", worker: bare);
        Assert.That(Events, Is.Empty);

        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/close-account.json", [], SetAt.AddMinutes(5)));
        Set(at: SetAt.AddMinutes(10));
        Assert.That(Events, Is.Empty);
    }
}
