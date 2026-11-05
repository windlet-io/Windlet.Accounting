using Adapter;
using Domain.Aggregates;
using Domain.Events;
using Microsoft.Extensions.Logging.Abstractions;
using Tests.Fakes;

namespace Tests;

/// <summary>
/// The platform's settings, set by an administrator through the Worker (behavioralstate/spec#148): one stream for the
/// platform, each setting its own timeline. Assertions read the EVENTS the repository stored and what a following command
/// appends, never a field.
/// </summary>
public class ConfiguringPlatformTests
{
    private const string PlatformId = "platform-001";
    private const string AdminId = "9a1b2c3d-0000-4000-8000-00000000ad01";
    private static readonly DateTime SetAt = new(2026, 10, 28, 10, 0, 0, DateTimeKind.Utc);

    private Worker _sut = null!;
    private InMemoryDomainRepository _repo = null!;

    [SetUp]
    public void Setup()
    {
        _repo = new InMemoryDomainRepository();
        _sut = new Worker(_repo, new WorkerOptions { UtcNow = () => SetAt }, NullLogger.Instance, SchemaCatalogue.FromDirectory());
    }

    private void Set(string? value = null, string? name = null, DateTime? at = null, Worker? worker = null)
    {
        var edits = new Dictionary<string, dynamic?>();
        if (value is not null) edits["Value"] = value;
        if (name is not null) edits["Name"] = name;
        (worker ?? _sut).Process(Helpers.BuildCloudRequest("./PayloadSamples/set-platform-setting.json", edits, at ?? SetAt));
    }

    private List<PlatformSettingSetV1> Events =>
        _repo.EventStore.TryGetValue(PlatformId, out var e) ? e.Cast<PlatformSettingSetV1>().ToList() : [];

    [Test]
    public void A_value_as_long_as_the_menus_offers_may_be_is_recorded_and_the_schema_refuses_a_longer_one()
    {
        var longest = new string('a', ConfiguringPlatform.ValueMaxLength);
        Set(longest);
        Assert.That(Events.Single().Value, Is.EqualTo(longest));
        Assert.Throws<ArgumentException>(() => Set(longest + "a", at: SetAt.AddMinutes(1)));
        Assert.That(Events, Has.Count.EqualTo(1));
    }

    [Test]
    public void A_setting_that_names_no_sender_is_no_fact_since_a_setting_has_an_author()
    {
        var request = Helpers.BuildCloudRequest("./PayloadSamples/set-platform-setting.json", SetAt);
        var data = System.Text.Json.Nodes.JsonNode.Parse(request.Data.ToString()!)!.AsObject();
        data.Remove(Sender.IdField);
        data.Remove(Sender.KindField);
        request.Data = data.ToJsonString();

        _sut.Process(request);

        Assert.That(Events, Is.Empty);
    }

    [Test]
    public void A_setting_set_is_one_fact_on_the_platforms_stream_its_administrator_the_sender_in_its_metadata()
    {
        Set();

        var evt = Events.Single();
        Assert.Multiple(() =>
        {
            Assert.That(evt.Name, Is.EqualTo("registry.quota_bytes"));
            Assert.That(evt.Value, Is.EqualTo("107374182400"));
            Assert.That((evt.Metadata[Sender.IdKey], evt.Metadata[Sender.KindKey]), Is.EqualTo((AdminId, "admin")));
            Assert.That(evt.SetAt, Is.EqualTo(SetAt));
            Assert.That(evt.Metadata["$correlationId"], Is.EqualTo(PlatformId));
            Assert.That(evt.Metadata.ContainsKey("tenant-id"), Is.False, "the platform's settings are no account's");
        });
    }

    [Test]
    public void The_value_a_setting_already_holds_appends_nothing()
    {
        Set();
        Set(at: SetAt.AddMinutes(1));

        Assert.That(Events, Has.Count.EqualTo(1));
    }

    [Test]
    public void A_new_value_later_is_a_second_fact()
    {
        Set();
        Set("53687091200", at: SetAt.AddMinutes(1));

        Assert.That(Events.Select(e => e.Value), Is.EqualTo(new[] { "107374182400", "53687091200" }));
    }

    [Test]
    public void A_command_stamped_at_or_before_the_settings_last_change_is_a_replay_and_changes_nothing()
    {
        Set("53687091200", at: SetAt.AddMinutes(5));
        Set("107374182400", at: SetAt.AddMinutes(5));
        Set("214748364800", at: SetAt.AddMinutes(1));

        Assert.That(Events.Select(e => e.Value), Is.EqualTo(new[] { "53687091200" }));
    }

    [Test]
    public void Each_setting_is_its_own_timeline()
    {
        Set(at: SetAt.AddMinutes(5));
        Set("3", name: "registry.other_setting", at: SetAt.AddMinutes(1));

        Assert.That(Events.Select(e => e.Name), Is.EqualTo(new[] { "registry.quota_bytes", "registry.other_setting" }));
    }

    [Test]
    public void The_schema_refuses_a_name_outside_the_shape_and_a_blank_value()
    {
        Assert.Multiple(() =>
        {
            Assert.Throws<ArgumentException>(() => Set(name: "Registry Quota"));
            Assert.Throws<ArgumentException>(() => Set(name: "registry.quota_bytes\n"));
            Assert.Throws<ArgumentException>(() => Set(" "));
        });
        Assert.That(Events, Is.Empty);
    }

    [Test]
    public void Behind_the_schema_the_aggregate_drops_an_unusable_name_or_value_silently()
    {
        var bare = new Worker(_repo, new WorkerOptions { UtcNow = () => SetAt }, NullLogger.Instance);

        Set(name: "quota", worker: bare);
        Set(name: "registry.quota_bytes\n", worker: bare);
        Set(" ", worker: bare);

        Assert.That(Events, Is.Empty);
    }
}
