using Adapter;
using Domain.Events;
using Domain.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Tests.Fakes;

namespace Tests;

/// <summary>
/// The agent self-onboarding flow end to end through the Worker: request → approve/deny → claim, plus every
/// guard. Assertions read the EVENTS the repository stored (the aggregates expose nothing but their id and
/// their handlers; state is the Synchroniser's business) and the behaviour a following command shows.
/// </summary>
public class RegisteringTests
{
    private const string RegistrationId = "9d2f7b1e-3c4a-4e5f-8a6b-7c8d9e0f1a2b";
    private const string TenantId = "CORR-PORT-001";
    private const string MintedCode = "CDFGHJKM";
    private const string Hash = "abcdefabcdefabcdefabcdefabcdefabcdefabcdefabcdefabcdefabcdefabcd";
    private static readonly DateTime RequestedAt = new(2026, 9, 13, 10, 10, 0, DateTimeKind.Utc);

    private Worker _sut = null!;
    private InMemoryDomainRepository _repo = null!;

    [SetUp]
    public void Setup()
    {
        _repo = new InMemoryDomainRepository();
        _sut = new Worker(_repo, new WorkerOptions { MintUserCode = () => MintedCode, UtcNow = () => RequestedAt }, NullLogger.Instance, SchemaCatalogue.FromDirectory());
    }

    /// <summary>A worker that validates nothing: for the aggregate's own guards, behind the schema's.</summary>
    private Worker Bare() => new(_repo, new WorkerOptions { MintUserCode = () => MintedCode, UtcNow = () => RequestedAt }, NullLogger.Instance);

    private void Request(Dictionary<string, dynamic?>? edits = null, DateTime? at = null) =>
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/request-registration.json", edits ?? [], at ?? RequestedAt));
    private void Onboard() => _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual.json"));
    private void Approve(DateTime? at = null, Dictionary<string, dynamic?>? edits = null) =>
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/approve-registration.json", edits ?? [], at ?? RequestedAt.AddMinutes(2)));
    private void Deny() => _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/deny-registration.json"));
    private void Claim(Dictionary<string, dynamic?>? edits = null) =>
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/claim-registration.json", edits ?? [], RequestedAt.AddMinutes(3)));

    private List<Evento.Event> RegistrationEvents => _repo.EventStore.TryGetValue(RegistrationId, out var e) ? e : [];
    private List<Evento.Event> AccountEvents => _repo.EventStore.TryGetValue(TenantId, out var e) ? e : [];

    [Test]
    public void Request_mints_a_pending_registration_with_code_and_ttl()
    {
        Request();

        var evt = RegistrationEvents.Single() as RegistrationRequestedV1;
        Assert.That(evt, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(evt!.UserCode, Is.EqualTo(MintedCode));
            Assert.That(evt.AgentLabel, Is.EqualTo("Claude Desktop on Riccardo's laptop"));
            Assert.That(evt.Email, Is.EqualTo("owner@example.com"));
            Assert.That(evt.CreatedAt, Is.EqualTo(RequestedAt));
            Assert.That(evt.ExpiresAt, Is.EqualTo(RequestedAt.AddMinutes(15)));
            Assert.That(evt.Metadata["$correlationId"], Is.EqualTo(RegistrationId));
            Assert.That(evt.Metadata.ContainsKey("tenant-id"), Is.False, "a request belongs to nobody yet");
        });
    }

    [Test]
    public void Request_records_the_connection_name_and_the_credential_lifetime_the_agent_asked_for()
    {
        Request(new Dictionary<string, dynamic?> { ["Connection"] = "acme-payroll-dev", ["CredentialLifetime"] = "session" });
        var evt = (RegistrationRequestedV1)RegistrationEvents.Single();
        Assert.That((evt.Connection, evt.CredentialLifetime), Is.EqualTo(((string?)"acme-payroll-dev", "session")));
    }

    [Test]
    public void Request_without_a_connection_or_a_lifetime_is_durable_and_unnamed_and_a_name_that_is_not_one_is_dropped()
    {
        Request();
        Assert.That((((RegistrationRequestedV1)RegistrationEvents.Single()).Connection, ((RegistrationRequestedV1)RegistrationEvents.Single()).CredentialLifetime),
            Is.EqualTo(((string?)null, "durable")));

        _repo = new InMemoryDomainRepository();
        _sut = Bare();
        Request(new Dictionary<string, dynamic?> { ["Connection"] = "Not A Name!", ["CredentialLifetime"] = "forever" });
        Assert.That((((RegistrationRequestedV1)RegistrationEvents.Single()).Connection, ((RegistrationRequestedV1)RegistrationEvents.Single()).CredentialLifetime),
            Is.EqualTo(((string?)null, "durable")), "the aggregate's own guard, behind the schema's");
    }

    [Test]
    public void A_request_without_a_schema_is_refused_by_name()
    {
        var request = Helpers.BuildCloudRequest("./PayloadSamples/request-registration.json", [], RequestedAt);
        request.DataSchema = null!;

        var refusal = Assert.Throws<ArgumentException>(() => _sut.Process(request));
        Assert.That(refusal!.Message, Does.Contain("DataSchema"));
        Assert.That(RegistrationEvents, Is.Empty);
    }

    [Test]
    public void A_request_without_a_source_is_refused_by_name()
    {
        var request = Helpers.BuildCloudRequest("./PayloadSamples/request-registration.json", [], RequestedAt);
        request.Source = null!;

        var refusal = Assert.Throws<ArgumentException>(() => _sut.Process(request));
        Assert.That(refusal!.Message, Does.Contain("Source"));
        Assert.That(RegistrationEvents, Is.Empty);
    }

    [Test]
    public void A_connection_name_with_a_trailing_newline_is_not_one()
    {
        Assert.Throws<ArgumentException>(() => Request(new Dictionary<string, dynamic?> { ["Connection"] = "acme\n" }), "the schema refuses it");
        Assert.That(RegistrationEvents, Is.Empty);

        _sut = Bare();
        Request(new Dictionary<string, dynamic?> { ["Connection"] = "acme\n" });
        Assert.That(((RegistrationRequestedV1)RegistrationEvents.Single()).Connection, Is.Null, "the aggregate's own guard, behind the schema's");
    }

    [Test]
    public void Request_redelivered_raises_once()
    {
        Request();
        Request();
        Assert.That(RegistrationEvents, Has.Count.EqualTo(1));
    }

    [Test]
    public void Request_with_an_unusable_label_is_ignored()
    {
        Request(new Dictionary<string, dynamic?> { ["AgentLabel"] = "     " });
        Assert.That(RegistrationEvents, Is.Empty);
    }

    [Test]
    public void Request_strips_controls_from_the_label_and_drops_a_malformed_email()
    {
        Request(new Dictionary<string, dynamic?> { ["AgentLabel"] = "  Claude​ on ﻿my box ", ["Email"] = "not an email" });
        var evt = (RegistrationRequestedV1)RegistrationEvents.Single();
        Assert.That(evt.AgentLabel, Is.EqualTo("Claude​ on my box"));
        Assert.That(evt.Email, Is.Null);
    }

    [Test]
    public void Request_with_a_non_uuid_id_is_ignored()
    {
        // The aggregate's own guard, behind the schema's: a payload the schema refuses never reaches it, and the guard still holds for one that did.
        _sut = Bare();
        Request(new Dictionary<string, dynamic?> { ["CorrelationId"] = "not-a-device-code" });
        Assert.That(_repo.EventStore, Is.Empty);
    }

    [Test]
    public void Request_without_an_envelope_time_measures_the_window_from_the_platform_clock()
    {
        Request(at: default(DateTime));
        var evt = (RegistrationRequestedV1)RegistrationEvents.Single();
        Assert.That(evt.CreatedAt, Is.EqualTo(RequestedAt));
        Assert.That(evt.ExpiresAt, Is.EqualTo(RequestedAt.AddMinutes(15)));
    }

    [Test]
    public void Request_with_a_future_envelope_time_cannot_extend_its_own_window()
    {
        Request(at: RequestedAt.AddYears(70));
        var evt = (RegistrationRequestedV1)RegistrationEvents.Single();
        Assert.That(evt.ExpiresAt, Is.EqualTo(RequestedAt.AddMinutes(15)), "the platform clock bounds the window, never the agent's stamp");
    }

    [Test]
    public void Approve_with_the_right_code_binds_the_tenant()
    {
        Request();
        Approve();

        var evt = RegistrationEvents.Last() as RegistrationApprovedV1;
        Assert.That(evt, Is.Not.Null);
        Assert.That(evt!.TenantId, Is.EqualTo(TenantId));
        Assert.That(evt.ApprovedAt, Is.EqualTo(RequestedAt.AddMinutes(2)));
        Assert.That(evt.Metadata["tenant-id"], Is.EqualTo(TenantId));
    }

    [Test]
    public void Approve_accepts_any_formatting_of_the_code()
    {
        Request();
        Approve(edits: new Dictionary<string, dynamic?> { ["UserCode"] = "cdfg hjkm" });
        Assert.That(RegistrationEvents.Last(), Is.TypeOf<RegistrationApprovedV1>());
    }

    [Test]
    public void Approve_with_the_wrong_code_does_nothing()
    {
        Request();
        Approve(edits: new Dictionary<string, dynamic?> { ["UserCode"] = "CDFGHJKN" });
        Assert.That(RegistrationEvents, Has.Count.EqualTo(1));
    }

    [Test]
    public void Approve_after_the_ttl_does_nothing()
    {
        Request();
        Approve(at: RequestedAt.AddMinutes(16));
        Assert.That(RegistrationEvents, Has.Count.EqualTo(1));
    }

    [Test]
    public void Approve_twice_raises_once()
    {
        Request();
        Approve();
        Approve();
        Assert.That(RegistrationEvents.OfType<RegistrationApprovedV1>().Count(), Is.EqualTo(1));
    }

    [Test]
    public void Approve_of_an_unknown_registration_is_a_quiet_no_op()
    {
        Assert.DoesNotThrow(() => Approve());
        Assert.That(_repo.EventStore, Is.Empty);
    }

    [Test]
    public void Deny_records_the_reason_and_closes_the_registration()
    {
        Request();
        Deny();
        var evt = RegistrationEvents.Last() as RegistrationDeniedV1;
        Assert.That(evt, Is.Not.Null);
        Assert.That(evt!.TenantId, Is.EqualTo(TenantId));
        Assert.That(evt.Reason, Is.EqualTo("Not my agent.\nAsked nobody."), "multi-line prose keeps its newlines");

        Approve();
        Onboard();
        Claim();
        Assert.That(RegistrationEvents, Has.Count.EqualTo(2), "a denied registration cannot be approved or claimed");
        Assert.That(AccountEvents.OfType<ApiKeyGeneratedV2>(), Is.Empty);
    }

    [Test]
    public void Claim_records_the_key_on_the_account_first_and_marks_the_registration_claimed()
    {
        Onboard();
        Request();
        Approve();
        Claim();

        var key = AccountEvents.OfType<ApiKeyGeneratedV2>().Single();
        Assert.Multiple(() =>
        {
            Assert.That(key.Hash, Is.EqualTo(Hash));
            Assert.That(key.KeyLabel, Is.EqualTo("Claude Desktop on Riccardo's laptop"));
            Assert.That(key.Metadata["$correlationId"], Is.EqualTo(TenantId), "the account stream is keyed on the tenant, never on the device code");
            Assert.That(key.Metadata["tenant-id"], Is.EqualTo(TenantId));
        });
        var claimed = RegistrationEvents.Last() as RegistrationClaimedV1;
        Assert.That(claimed, Is.Not.Null);
        Assert.That(claimed!.TenantId, Is.EqualTo(TenantId));
        Assert.That(claimed.KeyLabel, Is.EqualTo("Claude Desktop on Riccardo's laptop"));
    }

    [Test]
    public void Claim_redelivered_changes_nothing()
    {
        Onboard();
        Request();
        Approve();
        Claim();
        Claim();
        Assert.That(AccountEvents.OfType<ApiKeyGeneratedV2>().Count(), Is.EqualTo(1));
        Assert.That(RegistrationEvents.OfType<RegistrationClaimedV1>().Count(), Is.EqualTo(1));
    }

    // The Worker saves the account, then the registration: a crash between the two leaves the registration approved and the
    // claim redelivered. A revoke that landed in between is the account's later word, so the redelivery brings no key back.
    [Test]
    public void Claim_redelivered_after_its_key_was_revoked_brings_no_key_back()
    {
        Onboard();
        Request();
        Approve();
        Claim();
        RegistrationEvents.RemoveAll(e => e is RegistrationClaimedV1);
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/revoke-api-key.json", new Dictionary<string, dynamic?> { ["KeyId"] = AccountEvents.OfType<ApiKeyGeneratedV2>().Single().KeyId }, RequestedAt.AddMinutes(4)));
        Claim();

        Assert.That(AccountEvents.OfType<ApiKeyGeneratedV2>().Count(), Is.EqualTo(1));
        Assert.That(AccountEvents.Last(), Is.TypeOf<ApiKeyRevokedV2>());
        Assert.That(RegistrationEvents.Last(), Is.TypeOf<RegistrationClaimedV1>(), "the registration still completes");
    }

    // The account's last change can be stamped after the claim (a page key minted a moment before, on another clock): the
    // claim still records its key, since a registration that completes without it would leave the agent nothing to collect.
    [Test]
    public void Claim_stamped_before_the_accounts_last_change_still_records_its_key()
    {
        Onboard();
        Request();
        Approve();
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/generate-api-key.json", [], RequestedAt.AddMinutes(10)));
        Claim();

        Assert.That(AccountEvents.OfType<ApiKeyGeneratedV2>().Last().Hash, Is.EqualTo(Hash));
        Assert.That(RegistrationEvents.Last(), Is.TypeOf<RegistrationClaimedV1>());

        // …and the page's command redelivered is still a replay, by its hash.
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/generate-api-key.json", [], RequestedAt.AddMinutes(10)));
        Assert.That(AccountEvents.OfType<ApiKeyGeneratedV2>().Count(), Is.EqualTo(2));
        Assert.That(AccountEvents.OfType<ApiKeyGeneratedV2>().Last().Hash, Is.EqualTo(Hash), "the agent's key stands");
    }

    // A closed account records no key from a claim; the registration still marks itself claimed, so its device code
    // redeems nothing a second time.
    [Test]
    public void Claim_for_a_closed_account_records_no_key()
    {
        Onboard();
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/close-account.json", [], RequestedAt.AddMinutes(1)));
        Request();
        Approve();
        Claim();

        Assert.That(AccountEvents.OfType<ApiKeyGeneratedV2>(), Is.Empty, "a closed account takes no key");
        Assert.That(AccountEvents.Last(), Is.TypeOf<AccountClosedV1>());
        Assert.That(RegistrationEvents.Last(), Is.TypeOf<RegistrationClaimedV1>(), "the registration completes with nothing to redeem");
    }

    [Test]
    public void Claim_on_an_account_holding_the_most_keys_records_no_key_and_leaves_the_registration_approved()
    {
        Onboard();
        Request();
        Approve();
        for (var i = 0; i < 10; i++)
            _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/generate-api-key.json", new Dictionary<string, dynamic?> { ["TenantId"] = TenantId, ["Hash"] = $"hash-{i}" }, RequestedAt.AddMinutes(2)));
        var keysBefore = AccountEvents.Count;
        var registrationBefore = RegistrationEvents.Count;

        Claim();

        Assert.That(AccountEvents, Has.Count.EqualTo(keysBefore), "no key past the most");
        Assert.That(RegistrationEvents, Has.Count.EqualTo(registrationBefore), "still approved, never claimed with no key");
    }

    [Test]
    public void Claim_before_approval_does_nothing()
    {
        Onboard();
        Request();
        Claim();
        Assert.That(AccountEvents.OfType<ApiKeyGeneratedV2>(), Is.Empty);
        Assert.That(RegistrationEvents, Has.Count.EqualTo(1));
    }

    [Test]
    public void Claim_for_another_tenant_does_nothing()
    {
        Onboard();
        Request();
        Approve();
        // Approved for one tenant, claimed for another: the registration's own tenant guard refuses, before any account is asked.
        Claim(new Dictionary<string, dynamic?> { ["TenantId"] = "CORR-PORT-002" });
        Assert.That(AccountEvents.OfType<ApiKeyGeneratedV2>(), Is.Empty);
        Assert.That(RegistrationEvents.OfType<RegistrationClaimedV1>(), Is.Empty);
    }

    [Test]
    public void Claim_with_a_malformed_hash_does_nothing()
    {
        // The aggregate's own guard, behind the schema's: a payload the schema refuses never reaches it, and the guard still holds for one that did.
        _sut = Bare();
        Onboard();
        Request();
        Approve();
        Claim(new Dictionary<string, dynamic?> { ["KeyHash"] = "ABCDEF" });
        Assert.That(AccountEvents.OfType<ApiKeyGeneratedV2>(), Is.Empty);
        Assert.That(RegistrationEvents.OfType<RegistrationClaimedV1>(), Is.Empty);
    }

    [Test]
    public void Claim_without_an_account_leaves_the_registration_approved_and_claimable_later()
    {
        Request();
        Approve();
        Claim();
        Assert.That(RegistrationEvents.OfType<RegistrationClaimedV1>(), Is.Empty);

        Onboard();
        Claim();
        Assert.That(AccountEvents.OfType<ApiKeyGeneratedV2>().Count(), Is.EqualTo(1));
        Assert.That(RegistrationEvents.OfType<RegistrationClaimedV1>().Count(), Is.EqualTo(1));
    }

    [Test]
    public void No_registration_event_ever_carries_a_hash()
    {
        Onboard();
        Request();
        Approve();
        Claim();
        foreach (var evt in RegistrationEvents)
        {
            var json = System.Text.Json.JsonSerializer.Serialize(evt, evt.GetType());
            Assert.That(json, Does.Not.Contain(Hash), $"{evt.GetType().Name} leaked the key hash");
        }
    }

    [Test]
    public void User_codes_are_unambiguous_and_normalise()
    {
        Assert.That(UserCodes.Alphabet, Does.Not.Contain("0").And.Not.Contain("O").And.Not.Contain("1").And.Not.Contain("I").And.Not.Contain("A").And.Not.Contain("E"));
        Assert.That(UserCodes.Normalize("cdfg-hjkm"), Is.EqualTo("CDFGHJKM"));
        Assert.That(UserCodes.IsValid("CDFG HJKM"), Is.True);
        Assert.That(UserCodes.IsValid("CDFGHJKA"), Is.False, "A is not in the alphabet");
        for (var i = 0; i < 50; i++) Assert.That(UserCodes.IsValid(UserCodes.Mint()), Is.True);
    }
}
