using System.Text.Json;
using Adapter;
using Domain.Events;
using Domain.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Tests.Fakes;

namespace Tests;

/// <summary>
/// A person's own key for a model provider: on the account's stream only encrypted, with its last four characters, each provider
/// its own timeline. Assertions read the EVENTS the repository stored.
/// </summary>
public class ModelProviderKeyTests
{
    private const string TenantId = "CORR-PORT-001";
    private const string TheKey = "test-not-a-real-key-1234";
    private static readonly DateTime OnboardedAt = new(2025, 5, 1, 10, 48, 50, 841, DateTimeKind.Utc);
    private static readonly DateTime SetAt = new(2025, 5, 1, 11, 0, 0, DateTimeKind.Utc);
    private static readonly string CipherKey = Convert.ToBase64String(new byte[32]);

    private Worker _sut = null!;
    private InMemoryDomainRepository _repo = null!;

    [SetUp]
    public void Setup()
    {
        _repo = new InMemoryDomainRepository();
        _sut = new Worker(_repo, new WorkerOptions { UtcNow = () => OnboardedAt, Encryption = new AesGcmEncryption(CipherKey) }, NullLogger.Instance, SchemaCatalogue.FromDirectory());
    }

    private void Onboard() => _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual.json", [], OnboardedAt));

    private void Set(string? key = null, DateTime? at = null, Worker? worker = null)
    {
        var edits = new Dictionary<string, dynamic?>();
        if (key is not null) edits["ProviderKey"] = key;
        (worker ?? _sut).Process(Helpers.BuildCloudRequest("./PayloadSamples/set-model-provider-key.json", edits, at ?? SetAt));
    }

    private void Clear(DateTime at) =>
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/clear-model-provider-key.json", new Dictionary<string, dynamic?>(), at));

    private List<object> Events => _repo.EventStore.TryGetValue(TenantId, out var e) ? [.. e] : [];

    [Test]
    public void The_key_reaches_the_stream_only_encrypted_with_its_last_four()
    {
        Onboard();
        Set();

        var evt = Events.OfType<ModelProviderKeySetV1>().Single();
        Assert.Multiple(() =>
        {
            Assert.That(evt.Provider, Is.EqualTo("openai"));
            Assert.That(evt.KeyHint, Is.EqualTo("1234"));
            Assert.That(evt.SetAt, Is.EqualTo(SetAt));
            Assert.That(evt.KeyCiphertext, Does.Not.Contain(TheKey));
            Assert.That(JsonSerializer.Serialize(evt, evt.GetType()), Does.Not.Contain(TheKey));
            Assert.That(JsonSerializer.Serialize(evt.Metadata), Does.Not.Contain(TheKey));
        });
    }

    [Test]
    public void The_ciphertext_is_nonce_tag_and_text_so_the_edge_can_read_it()
    {
        var cipher = new AesGcmEncryption(CipherKey).Encrypt(TheKey);
        var bytes = Convert.FromBase64String(cipher);
        using var aes = new System.Security.Cryptography.AesGcm(new byte[32], 16);
        var plain = new byte[bytes.Length - 28];
        aes.Decrypt(bytes[..12], bytes[28..], bytes[12..28], plain);
        Assert.That(System.Text.Encoding.UTF8.GetString(plain), Is.EqualTo(TheKey));
    }

    [Test]
    public void A_redelivered_command_appends_nothing_and_a_later_key_supersedes()
    {
        Onboard();
        Set();
        Set();
        Set("test-not-a-real-key-5678", SetAt.AddMinutes(1));

        Assert.That(Events.OfType<ModelProviderKeySetV1>().Select(e => e.KeyHint), Is.EqualTo(new[] { "1234", "5678" }));
    }

    [Test]
    public void Cleared_once_and_a_late_redelivery_of_the_set_does_not_bring_it_back()
    {
        Onboard();
        Set();
        Clear(SetAt.AddMinutes(1));
        Clear(SetAt.AddMinutes(2));
        Set(at: SetAt);

        Assert.Multiple(() =>
        {
            Assert.That(Events.OfType<ModelProviderKeyClearedV1>().Single().Provider, Is.EqualTo("openai"));
            Assert.That(Events.OfType<ModelProviderKeySetV1>().Count(), Is.EqualTo(1));
        });
    }

    [Test]
    public void Clearing_a_key_never_set_appends_nothing()
    {
        Onboard();
        Clear(SetAt);

        Assert.That(Events.OfType<ModelProviderKeyClearedV1>(), Is.Empty);
    }

    [TestCase("two words that are long enough")]
    [TestCase("line\nbreak that is long enough")]
    public void What_is_not_one_line_of_printable_text_is_no_key(string key)
    {
        Onboard();
        Set(key);

        Assert.That(Events.OfType<ModelProviderKeySetV1>(), Is.Empty);
    }

    [TestCase("abcd")]
    [TestCase("nineteen-characters")]
    public void A_key_too_short_to_hide_behind_its_last_four_is_refused_and_recorded_nowhere(string key)
    {
        Onboard();

        Assert.That(ModelProviders.ValidKey(key), Is.Null);
        Assert.That(() => Set(key), Throws.Exception);
        Assert.That(Events.OfType<ModelProviderKeySetV1>(), Is.Empty);
    }

    [Test]
    public void A_host_without_an_encryption_key_records_nothing()
    {
        Onboard();
        var bare = new Worker(_repo, new WorkerOptions { UtcNow = () => OnboardedAt }, NullLogger.Instance, SchemaCatalogue.FromDirectory());
        Set(worker: bare);

        Assert.That(Events.OfType<ModelProviderKeySetV1>(), Is.Empty);
    }

    [Test]
    public void A_refused_payload_does_not_carry_the_key_into_the_error()
    {
        var tooLong = new string('k', ModelProviders.KeyMaxLength + 1);
        var refusal = Assert.Catch(() => Set(tooLong));
        Assert.That(refusal!.Message, Does.Not.Contain(tooLong));
    }
}
