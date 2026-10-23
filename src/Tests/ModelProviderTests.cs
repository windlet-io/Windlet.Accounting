using Adapter;
using Domain.Events;
using Domain.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Tests.Fakes;

namespace Tests;

/// <summary>
/// The account's own key for a model provider (2026-09-28): set from the account page, stored ENCRYPTED on the event like a
/// broker's credential, superseded by a second set, dropped by a clear. Through the Worker with in-memory fakes; assertions on
/// the events and the state they rebuild.
/// </summary>
public class ModelProviderTests
{
    private const string TenantId = "CORR-PORT-001";
    private const string Key = "sk-test-0123456789abcdefWXYZ";
    private const string DevKey = "KCm3Fa4NIJBMrJssrBYLJfn5vs7vJJLJdOOg3rWbDQU=";
    private static readonly DateTime OnboardedAt = new(2025, 5, 1, 10, 48, 50, DateTimeKind.Utc);

    private Worker _sut = null!;
    private InMemoryDomainRepository _repo = null!;
    private readonly IEncryptionService _encryption = new AesGcmEncryption(DevKey);

    [SetUp]
    public void Setup()
    {
        _repo = new InMemoryDomainRepository();
        _sut = new Worker(_repo, new WorkerOptions(), NullLogger.Instance, _encryption);
    }

    private void Onboard() => _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual-beta.json"));
    private void Set(DateTime? at = null, Dictionary<string, dynamic>? edits = null) =>
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/set-model-provider-key.json", edits ?? [], at ?? OnboardedAt.AddMinutes(41)));
    private void Clear(DateTime? at = null, Dictionary<string, dynamic>? edits = null) =>
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/clear-model-provider-key.json", edits ?? [], at ?? OnboardedAt.AddMinutes(42)));

    private List<Evento.Event> Events => _repo.EventStore.TryGetValue(TenantId, out var e) ? e : [];

    [Test]
    public void Set_records_the_key_encrypted_with_its_hint_never_in_clear()
    {
        Onboard();
        Set();

        var evt = Events.Last() as ModelProviderKeySetV1;
        Assert.That(evt, Is.Not.Null);
        Assert.That((evt!.Provider, evt.KeyHint, evt.SetAt), Is.EqualTo(("openai", "WXYZ", OnboardedAt.AddMinutes(41))));
        Assert.That(evt.KeyCiphertext, Is.Not.EqualTo(Key).And.Not.Contain("sk-test"), "the stream never holds the key in clear");
        Assert.That(_encryption.Decrypt(evt.KeyCiphertext), Is.EqualTo(Key), "the Api, holding the same key, reads it back");
        Assert.That((evt.Metadata["$correlationId"], evt.Metadata["tenant-id"]), Is.EqualTo((TenantId, TenantId)));
    }

    [Test]
    public void A_second_set_supersedes_and_a_stale_or_malformed_set_raises_nothing()
    {
        Onboard();
        Set();
        Set(at: OnboardedAt.AddMinutes(43), edits: new Dictionary<string, dynamic> { ["ApiKey"] = "sk-second-key-ABCD" });
        Assert.That(Events.OfType<ModelProviderKeySetV1>().Count(), Is.EqualTo(2));
        var second = Events.OfType<ModelProviderKeySetV1>().Last();
        Assert.That((_encryption.Decrypt(second.KeyCiphertext), second.KeyHint), Is.EqualTo(("sk-second-key-ABCD", "ABCD")));

        Set(at: OnboardedAt.AddMinutes(41), edits: new Dictionary<string, dynamic> { ["ApiKey"] = "sk-older" });
        Set(at: OnboardedAt.AddMinutes(44), edits: new Dictionary<string, dynamic> { ["Provider"] = "Open AI!" });
        Set(at: OnboardedAt.AddMinutes(45), edits: new Dictionary<string, dynamic> { ["ApiKey"] = "sk-with space" });
        Set(at: OnboardedAt.AddMinutes(46), edits: new Dictionary<string, dynamic> { ["ApiKey"] = "" });
        Set(at: OnboardedAt.AddMinutes(47), edits: new Dictionary<string, dynamic> { ["ApiKey"] = new string('k', 513) });
        Assert.That(Events.OfType<ModelProviderKeySetV1>().Count(), Is.EqualTo(2),
            "a stale time, a malformed provider, a key with whitespace, an empty and an overlong key all raise nothing");
    }

    [Test]
    public void The_provider_is_normalised_and_each_provider_keeps_its_own_key()
    {
        Onboard();
        Set(edits: new Dictionary<string, dynamic> { ["Provider"] = " OpenAI " });
        Set(at: OnboardedAt.AddMinutes(43), edits: new Dictionary<string, dynamic> { ["Provider"] = "anthropic", ["ApiKey"] = "ak-1234" });
        Assert.That(Events.OfType<ModelProviderKeySetV1>().Select(e => e.Provider), Is.EqualTo(new[] { "openai", "anthropic" }));

        Clear(at: OnboardedAt.AddMinutes(44), edits: new Dictionary<string, dynamic> { ["Provider"] = "anthropic" });
        var cleared = Events.Last() as ModelProviderKeyClearedV1;
        Assert.That((cleared?.Provider, cleared?.ClearedAt), Is.EqualTo(("anthropic", (DateTime?)OnboardedAt.AddMinutes(44))));

        // The openai key survives its sibling's clear: a clear of it is still a change, a second clear is not.
        Clear(at: OnboardedAt.AddMinutes(45));
        Clear(at: OnboardedAt.AddMinutes(46));
        Clear(at: OnboardedAt.AddMinutes(47), edits: new Dictionary<string, dynamic> { ["Provider"] = "never-set" });
        Assert.That(Events.OfType<ModelProviderKeyClearedV1>().Count(), Is.EqualTo(2), "a clear of a key that is not there raises nothing");
    }

    [Test]
    public void Without_an_account_or_without_the_encryption_key_nothing_is_written_and_nothing_throws()
    {
        // No account: the command is ACKed with nothing to save.
        Assert.DoesNotThrow(() => Set());
        Assert.DoesNotThrow(() => Clear());
        Assert.That(_repo.EventStore, Is.Empty);

        // No ENCRYPTION_KEY: the key cannot be stored, so it is not — and the message is not poisoned either.
        Onboard();
        var blind = new Worker(_repo, new WorkerOptions(), NullLogger.Instance);
        Assert.DoesNotThrow(() => blind.Process(Helpers.BuildCloudRequest("./PayloadSamples/set-model-provider-key.json", [], OnboardedAt.AddMinutes(41))));
        Assert.That(Events.OfType<ModelProviderKeySetV1>(), Is.Empty);
    }

    [Test]
    public void The_key_rebuilds_on_the_aggregate_and_a_set_after_a_clear_is_a_new_key()
    {
        Onboard();
        Set();
        Clear(at: OnboardedAt.AddMinutes(43));
        Set(at: OnboardedAt.AddMinutes(44), edits: new Dictionary<string, dynamic> { ["ApiKey"] = "sk-third-key-EFGH" });

        var rebuilt = _repo.GetById<Domain.Aggregates.ManagingIndividual>(TenantId);
        Assert.That(rebuilt.UncommitedEvents(), Is.Empty);
        Assert.That(Events.Select(e => e.GetType().Name), Is.EqualTo(new[] { nameof(IndividualOnboardedV1), nameof(ModelProviderKeySetV1), nameof(ModelProviderKeyClearedV1), nameof(ModelProviderKeySetV1) }));
        Assert.That(Events.OfType<ModelProviderKeySetV1>().Last().KeyHint, Is.EqualTo("EFGH"));
    }
    [Test]
    public void Given_ClosedAccount_When_SetModelProviderKey_Then_NothingIsRecorded()
    {
        Onboard();
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/close-account.json", [], OnboardedAt.AddMinutes(40)));

        Set(at: OnboardedAt.AddMinutes(41));

        Assert.That(Events.OfType<ModelProviderKeySetV1>(), Is.Empty, "a closed account takes no key of the person's - nothing of theirs lands on it after the close");
        Assert.That(Events.Last(), Is.TypeOf<AccountClosedV1>());
    }
}
