using Adapter;
using Domain.Events;
using Microsoft.Extensions.Logging.Abstractions;
using Tests.Fakes;

namespace Tests;

/// <summary>
/// An administrator's agent registering for an admin key, through the Worker: the same life as a person's agent, the
/// approver an administrator, the key on the administrator's own stream. Assertions read the EVENTS the repository
/// stored and the behaviour a following command shows — never a field.
/// </summary>
public class AdminRegisteringTests
{
    private const string RegistrationId = "7a1c9e2d-5b3f-4a8c-9d6e-1f2a3b4c5d6e";
    private const string SecondRegistrationId = "7a1c9e2d-5b3f-4a8c-9d6e-1f2a3b4c5d6f";
    private const string AdminId = "9a1b2c3d-0000-4000-8000-00000000ad01";
    private const string OtherAdminId = "9a1b2c3d-0000-4000-8000-00000000ad02";
    private const string MintedCode = "CDFGHJKM";
    private const string Hash = "abcdefabcdefabcdefabcdefabcdefabcdefabcdefabcdefabcdefabcdefabcd";
    private const string SecondHash = "1111111111111111111111111111111111111111111111111111111111111111";
    private static readonly DateTime RequestedAt = new(2026, 10, 11, 10, 10, 0, DateTimeKind.Utc);

    private Worker _sut = null!;
    private InMemoryDomainRepository _repo = null!;

    [SetUp]
    public void Setup()
    {
        _repo = new InMemoryDomainRepository();
        _sut = WorkerAt(RequestedAt);
    }

    private Worker WorkerAt(DateTime utcNow) =>
        new(_repo, new WorkerOptions { MintUserCode = () => MintedCode, UtcNow = () => utcNow }, NullLogger.Instance, SchemaCatalogue.FromDirectory());
    /// <summary>A worker that validates nothing: for the aggregate's own guards, behind the schema's.</summary>
    private Worker Bare() => new(_repo, new WorkerOptions { MintUserCode = () => MintedCode, UtcNow = () => RequestedAt }, NullLogger.Instance);

    private void Request(Dictionary<string, dynamic?>? edits = null) =>
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/request-admin-registration.json", edits ?? [], RequestedAt));
    private void Approve(DateTime? at = null, Dictionary<string, dynamic?>? edits = null) =>
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/approve-admin-registration.json", edits ?? [], at ?? RequestedAt.AddMinutes(2)));
    private void Deny() => _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/deny-admin-registration.json"));
    private void Claim(Dictionary<string, dynamic?>? edits = null, DateTime? at = null) =>
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/claim-admin-registration.json", edits ?? [], at ?? RequestedAt.AddMinutes(3)));
    private void Revoke(DateTime? at = null) =>
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/revoke-admin-key.json", [], at ?? RequestedAt.AddMinutes(10)));

    private List<Evento.Event> RegistrationEvents => _repo.EventStore.TryGetValue(RegistrationId, out var e) ? e : [];
    private List<Evento.Event> AdminEvents => _repo.EventStore.TryGetValue(AdminId, out var e) ? e : [];

    [Test]
    public void A_request_is_a_pending_registration_with_a_code_and_a_window()
    {
        Request();

        var evt = RegistrationEvents.Single() as AdminRegistrationRequestedV1;
        Assert.That(evt, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(evt!.UserCode, Is.EqualTo(MintedCode));
            Assert.That(evt.AgentLabel, Is.EqualTo("Claude Code on the admin laptop"));
            Assert.That(evt.CreatedAt, Is.EqualTo(RequestedAt));
            Assert.That(evt.ExpiresAt, Is.EqualTo(RequestedAt.AddMinutes(15)));
            Assert.That(evt.Metadata["$correlationId"], Is.EqualTo(RegistrationId));
            Assert.That(evt.Metadata.ContainsKey("tenant-id"), Is.False, "an administrator's registration is nobody's tenant");
        });

        Request();
        Assert.That(RegistrationEvents, Has.Count.EqualTo(1), "a redelivered request raises once");
    }

    [Test]
    public void A_request_with_an_unusable_label_or_a_non_uuid_id_is_ignored()
    {
        // The aggregate's own guard, behind the schema's: a payload the schema refuses never reaches it, and the guard still holds for one that did.
        _sut = Bare();
        Request(new Dictionary<string, dynamic?> { ["AgentLabel"] = "     " });
        Request(new Dictionary<string, dynamic?> { ["CorrelationId"] = "not-a-device-code" });
        Assert.That(_repo.EventStore, Is.Empty);
    }

    [Test]
    public void An_administrator_approves_with_the_code_the_agent_showed_them_and_the_approval_names_them()
    {
        Request();
        Approve(edits: new Dictionary<string, dynamic?> { ["UserCode"] = "cdfg hjkm" });

        var evt = RegistrationEvents.Last() as AdminRegistrationApprovedV1;
        Assert.That(evt, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(evt!.AdminId, Is.EqualTo(AdminId));
            Assert.That(evt.AdminEmail, Is.EqualTo("admin@example.com"));
            Assert.That(evt.ApprovedAt, Is.EqualTo(RequestedAt.AddMinutes(2)));
            Assert.That(evt.Metadata.ContainsKey("tenant-id"), Is.False, "the approver is an administrator, not an account");
        });

        Approve();
        Assert.That(RegistrationEvents, Has.Count.EqualTo(2), "approved once");
    }

    [Test]
    public void A_wrong_code_an_expired_window_or_a_denied_request_approves_nothing()
    {
        Request();
        Approve(edits: new Dictionary<string, dynamic?> { ["UserCode"] = "CDFG-HJKK" });
        Assert.That(RegistrationEvents, Has.Count.EqualTo(1), "a wrong code is silence");

        var late = WorkerAt(RequestedAt.AddMinutes(16));
        late.Process(Helpers.BuildCloudRequest("./PayloadSamples/approve-admin-registration.json", [], RequestedAt.AddMinutes(16)));
        Assert.That(RegistrationEvents, Has.Count.EqualTo(1), "the window closed, by the platform clock");

        Deny();
        Assert.That(RegistrationEvents.Last(), Is.TypeOf<AdminRegistrationDeniedV1>());
        Assert.That(((AdminRegistrationDeniedV1)RegistrationEvents.Last()).Reason, Is.EqualTo("not my agent"));
        Assert.That(((AdminRegistrationDeniedV1)RegistrationEvents.Last()).AdminId, Is.EqualTo(AdminId));

        Approve();
        Claim();
        Assert.That(RegistrationEvents, Has.Count.EqualTo(2), "a denied request is neither approved nor claimed after");
        Assert.That(AdminEvents, Is.Empty);
    }

    [Test]
    public void A_decision_delivered_after_the_window_is_late_whatever_its_stamp_says()
    {
        Request();
        var late = WorkerAt(RequestedAt.AddHours(2));
        late.Process(Helpers.BuildCloudRequest("./PayloadSamples/approve-admin-registration.json", [], RequestedAt.AddMinutes(1)));
        Assert.That(RegistrationEvents, Has.Count.EqualTo(1), "stamped inside the window, delivered two hours later: not approved");
        late.Process(Helpers.BuildCloudRequest("./PayloadSamples/deny-admin-registration.json", [], RequestedAt.AddMinutes(1)));
        Assert.That(RegistrationEvents, Has.Count.EqualTo(1), "nor denied");
    }

    [Test]
    public void A_decision_without_an_envelope_time_records_the_platform_clock()
    {
        Request();
        Approve(at: default(DateTime));
        var evt = (AdminRegistrationApprovedV1)RegistrationEvents.Last();
        Assert.That(evt.ApprovedAt, Is.EqualTo(RequestedAt), "no stamp: the platform clock is the record");
    }

    [Test]
    public void An_unknown_registration_is_a_quiet_no_op_for_every_decision()
    {
        Assert.DoesNotThrow(() => Approve());
        Assert.DoesNotThrow(() => Deny());
        Assert.DoesNotThrow(() => Claim());
        Assert.DoesNotThrow(() => Revoke());
        Assert.That(_repo.EventStore, Is.Empty);
    }

    [Test]
    public void A_claim_puts_the_key_on_the_administrator_first_then_marks_the_request_claimed_once()
    {
        Request();
        Approve();
        Claim();

        var issued = AdminEvents.Single() as AdminKeyIssuedV1;
        Assert.That(issued, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(issued!.Hash, Is.EqualTo(Hash));
            Assert.That(issued.Label, Is.EqualTo("Claude Code on the admin laptop"));
            Assert.That(issued.Email, Is.EqualTo("admin@example.com"));
            Assert.That(issued.IssuedAt, Is.EqualTo(RequestedAt.AddMinutes(3)));
            Assert.That(issued.Metadata["$correlationId"], Is.EqualTo(AdminId), "the administrator's own stream");
            Assert.That(issued.Metadata.ContainsKey("tenant-id"), Is.False, "an administrator's key is nobody's tenant");
        });
        var claimed = RegistrationEvents.Last() as AdminRegistrationClaimedV1;
        Assert.That(claimed, Is.Not.Null);
        Assert.That(claimed!.AdminId, Is.EqualTo(AdminId));
        Assert.That(claimed.KeyLabel, Is.EqualTo("Claude Code on the admin laptop"));

        Claim();
        Assert.That(RegistrationEvents, Has.Count.EqualTo(3), "claimed once");
        Assert.That(AdminEvents, Has.Count.EqualTo(1), "the same hash is never re-recorded");
    }

    [Test]
    public void A_claim_by_another_administrator_of_an_unapproved_request_or_with_a_malformed_hash_issues_nothing()
    {
        // The aggregate's own guard, behind the schema's: a payload the schema refuses never reaches it, and the guard still holds for one that did.
        _sut = Bare();
        Request();
        Claim();
        Assert.That(AdminEvents, Is.Empty, "not approved");

        Approve();
        Claim(new Dictionary<string, dynamic?> { ["AdminId"] = OtherAdminId });
        Assert.That(AdminEvents, Is.Empty, "the approver is the only one whose key this is");
        Assert.That(_repo.EventStore.ContainsKey(OtherAdminId), Is.False);

        Claim(new Dictionary<string, dynamic?> { ["KeyHash"] = "ABCDEF" });
        Assert.That(AdminEvents, Is.Empty, "a malformed hash is refused");
        Assert.That(RegistrationEvents.OfType<AdminRegistrationClaimedV1>(), Is.Empty);
    }

    [Test]
    public void No_registration_event_ever_carries_a_hash()
    {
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
    public void A_claim_redelivered_after_a_revocation_puts_no_key_back_and_an_old_revocation_ends_no_newer_key()
    {
        Request();
        Approve();
        Claim();   // the key, stamped RequestedAt + 3 min

        Revoke(at: RequestedAt.AddMinutes(2));
        Assert.That(AdminEvents, Has.Count.EqualTo(1), "a revocation stamped before the key was issued is a replay: it ends nothing");

        Revoke(at: RequestedAt.AddMinutes(10));
        Assert.That(AdminEvents.Last(), Is.TypeOf<AdminKeyRevokedV1>());
        Assert.That(((AdminKeyRevokedV1)AdminEvents.Last()).RevokedAt, Is.EqualTo(RequestedAt.AddMinutes(10)));

        // The claim comes round again (a redelivery after a crash between the two saves), stamped as it was: before the revocation.
        Claim();
        Assert.That(AdminEvents, Has.Count.EqualTo(2), "a revoked key does not come back");

        // Another registration of the same administrator, claimed with a stamp older than the revocation: still a replay for the key.
        var second = new Dictionary<string, dynamic?> { ["CorrelationId"] = SecondRegistrationId };
        Request(second);
        Approve(edits: second);
        Claim(new Dictionary<string, dynamic?> { ["CorrelationId"] = SecondRegistrationId, ["KeyHash"] = SecondHash }, at: RequestedAt.AddMinutes(4));
        Assert.That(AdminEvents, Has.Count.EqualTo(2), "a claim stamped at or before the last change records no key");
    }

    [Test]
    public void One_key_per_administrator_a_second_registration_replaces_it_and_a_revocation_ends_it()
    {
        Request();
        Approve();
        Claim();
        Claim(new Dictionary<string, dynamic?> { ["KeyHash"] = SecondHash });
        Assert.That(AdminEvents, Has.Count.EqualTo(1), "a claimed request issues no second key");

        var second = new Dictionary<string, dynamic?> { ["CorrelationId"] = SecondRegistrationId };
        Request(second);
        Approve(edits: second);
        Claim(new Dictionary<string, dynamic?> { ["CorrelationId"] = SecondRegistrationId, ["KeyHash"] = SecondHash }, at: RequestedAt.AddMinutes(5));
        Assert.That(AdminEvents.OfType<AdminKeyIssuedV1>().Select(e => e.Hash), Is.EqualTo(new[] { Hash, SecondHash }), "the new key replaces the last on the one stream");
        Assert.That(_repo.EventStore[SecondRegistrationId].Last(), Is.TypeOf<AdminRegistrationClaimedV1>());

        Revoke();
        Assert.That(AdminEvents.Last(), Is.TypeOf<AdminKeyRevokedV1>());
        Revoke(at: RequestedAt.AddMinutes(11));
        Assert.That(AdminEvents, Has.Count.EqualTo(3), "revoked once: with no key there is nothing to end");
    }

    [Test]
    public void A_revocation_of_an_administrator_who_never_held_a_key_is_a_quiet_no_op()
    {
        Request();
        Approve();
        Assert.DoesNotThrow(() => Revoke());
        Assert.That(_repo.EventStore.ContainsKey(AdminId), Is.False);
    }
}
