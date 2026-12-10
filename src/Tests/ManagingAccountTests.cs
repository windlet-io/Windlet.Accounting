using Adapter;
using Domain.Events;
using Microsoft.Extensions.Logging.Abstractions;
using Tests.Fakes;

namespace Tests;

/// <summary>
/// The account through the Worker with the in-memory repository: opened once, its support thread, its key, its close.
/// Assertions read the EVENTS the repository stored and the behaviour a following command shows, never a field.
/// </summary>
public class ManagingAccountTests
{
    private const string TenantId = "CORR-PORT-001";
    private static readonly DateTime OnboardedAt = new(2025, 5, 1, 10, 48, 50, 841, DateTimeKind.Utc);
    private static readonly DateTime ClosedAt = new(2025, 5, 1, 12, 30, 0, DateTimeKind.Utc);

    private Worker _sut = null!;
    private InMemoryDomainRepository _repo = null!;

    [SetUp]
    public void Setup()
    {
        _repo = new InMemoryDomainRepository();
        _sut = new Worker(_repo, new WorkerOptions { UtcNow = () => OnboardedAt, MintUserCode = () => "CDFGHJKM" }, NullLogger.Instance, SchemaCatalogue.FromDirectory());
    }

    /// <summary>A worker that validates nothing: for the aggregate's own guards, behind the schema's.</summary>
    private Worker Bare() => new(_repo, new WorkerOptions { UtcNow = () => OnboardedAt, MintUserCode = () => "CDFGHJKM" }, NullLogger.Instance);

    private void Onboard(Dictionary<string, dynamic?>? edits = null, DateTime? at = null) =>
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual.json", edits ?? [], at ?? OnboardedAt));
    private void Feedback(DateTime at, Dictionary<string, dynamic?>? edits = null) =>
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/submit-feedback-1_0.json", edits ?? [], at));
    private void AdminReply(DateTime at, Dictionary<string, dynamic?>? edits = null) =>
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/submit-support-reply.json", edits ?? [], at));
    private void GenerateKey(DateTime? at = null, Dictionary<string, dynamic?>? edits = null) =>
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/generate-api-key.json", edits ?? [], at ?? OnboardedAt.AddHours(1)));
    private void Close(DateTime? at = null, Dictionary<string, dynamic?>? edits = null) =>
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/close-account.json", edits ?? [], at ?? ClosedAt));

    private void SetBilling(DateTime? at = null, Dictionary<string, dynamic?>? edits = null) =>
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/set-billing-identity.json", edits ?? [], at ?? OnboardedAt.AddHours(2)));

    private List<Evento.Event> AccountEvents => _repo.EventStore.TryGetValue(TenantId, out var e) ? e : [];
    private List<T> Of<T>() => AccountEvents.OfType<T>().ToList();

    // ── Onboarding: once, with the sign-in's email, nothing of a plan ──

    [Test]
    public void Given_OnboardIndividual_Then_The_Account_Opens_With_The_Email_Lowercased_And_The_Envelope_Time()
    {
        Onboard();

        var evt = AccountEvents.Single() as IndividualOnboardedV1;
        Assert.That(evt, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(evt!.Email, Is.EqualTo("ada@example.com"));
            Assert.That(evt.OnboardedAt, Is.EqualTo(OnboardedAt));
            Assert.That(evt.Metadata["$correlationId"], Is.EqualTo(TenantId));
            Assert.That(evt.Metadata["tenant-id"], Is.EqualTo(TenantId));
        });
    }

    [Test]
    public void Given_OnboardIndividual_Redelivered_Then_The_Account_Opens_Once()
    {
        Onboard();
        Onboard();
        Onboard(at: OnboardedAt.AddDays(1), edits: new Dictionary<string, dynamic?> { ["Email"] = "other@example.com" });

        Assert.That(AccountEvents, Has.Count.EqualTo(1), "a redelivery, or a later sign-in, adds nothing");
    }

    [Test]
    public void Given_OnboardIndividual_Without_A_Usable_Email_Then_The_Account_Still_Opens_With_None()
    {
        Onboard(new Dictionary<string, dynamic?> { ["Email"] = "not an email" });
        var evt = (IndividualOnboardedV1)AccountEvents.Single();
        Assert.That(evt.Email, Is.Empty, "the sign-in's subject opens the account; an email that is not one is dropped");
    }

    [Test]
    public void Given_OnboardIndividual_Without_An_Envelope_Time_Then_The_Platform_Clock_Is_The_Record()
    {
        Onboard(at: default(DateTime));
        Assert.That(((IndividualOnboardedV1)AccountEvents.Single()).OnboardedAt, Is.EqualTo(OnboardedAt));
    }

    // ── The keys: several, each minted on the account page or claimed, each revoked on its own ──

    [Test]
    public void Given_OnboardedIndividual_When_GenerateApiKey_Then_ApiKeyGenerated_OnTheAccountStream()
    {
        Onboard();
        GenerateKey();

        var evt = Of<ApiKeyGeneratedV2>().Single();
        Assert.Multiple(() =>
        {
            Assert.That(evt.Hash, Is.EqualTo("abc123XYZ-hash-value"));
            Assert.That(evt.Metadata["$correlationId"], Is.EqualTo(TenantId));
            Assert.That(evt.Metadata["tenant-id"], Is.EqualTo(TenantId));
        });
    }

    [Test]
    public void Given_NoIndividual_When_GenerateApiKey_Then_NoEvent_AndTheMessageIsAcked()
    {
        Assert.DoesNotThrow(() => GenerateKey());
        Assert.That(_repo.EventStore, Is.Empty);
    }

    [Test]
    public void Given_OnboardedIndividual_When_GenerateApiKey_IsRedelivered_Then_NoSecondKey()
    {
        Onboard();
        GenerateKey();
        GenerateKey();
        GenerateKey(at: OnboardedAt.AddMinutes(30));
        Assert.That(Of<ApiKeyGeneratedV2>(), Has.Count.EqualTo(1), "the same hash is the same key, whatever its stamp");
    }

    [Test]
    public void Given_A_Key_When_Another_Is_Generated_Whatever_Its_Stamp_Then_Both_Stand_Under_Their_Own_Ids()
    {
        Onboard();
        GenerateKey();
        GenerateKey(at: OnboardedAt.AddMinutes(30), edits: new Dictionary<string, dynamic?> { ["Hash"] = "a-second-hash" });

        var keys = Of<ApiKeyGeneratedV2>();
        Assert.That(keys.Select(e => e.Hash), Is.EqualTo(new[] { "abc123XYZ-hash-value", "a-second-hash" }), "a mint and a sign-in may cross");
        Assert.That(keys[0].KeyId, Is.Not.EqualTo(keys[1].KeyId));
        Assert.That(keys[0].KeyId, Does.Match("^[0-9a-f]{16}$"));
        Assert.That(Of<ApiKeyRevokedV2>(), Is.Empty, "a new key cuts off nothing");
    }

    [Test]
    public void Given_An_Account_At_The_Bound_When_GenerateApiKey_Then_NoKey_Until_One_Is_Revoked()
    {
        Onboard();
        for (var i = 0; i < 11; i++)
            GenerateKey(at: OnboardedAt.AddMinutes(i + 1), edits: new Dictionary<string, dynamic?> { ["Hash"] = $"hash-{i}" });
        Assert.That(Of<ApiKeyGeneratedV2>(), Has.Count.EqualTo(10), "the eleventh takes no room");

        RevokeKey(edits: new Dictionary<string, dynamic?> { ["KeyId"] = Of<ApiKeyGeneratedV2>()[0].KeyId });
        GenerateKey(at: OnboardedAt.AddHours(3), edits: new Dictionary<string, dynamic?> { ["Hash"] = "hash-after" });
        Assert.That(Of<ApiKeyGeneratedV2>().Last().Hash, Is.EqualTo("hash-after"));
    }

    [Test]
    public void Given_A_Key_From_Before_Several_When_Others_Come_Then_It_Stands_As_Default_And_Is_Revoked_By_That_Id()
    {
        Onboard();
        _repo.EventStore[TenantId].Add(new ApiKeyGeneratedV1("an-old-hash", new Dictionary<string, string> { ["$correlationId"] = TenantId, ["$applies"] = OnboardedAt.AddMinutes(1).ToString("O") }, "windlet"));

        GenerateKey(at: OnboardedAt.AddMinutes(30), edits: new Dictionary<string, dynamic?> { ["Hash"] = "an-old-hash" });
        Assert.That(Of<ApiKeyGeneratedV2>(), Is.Empty, "the hash it held is still known");

        GenerateKey();
        RevokeKey();
        RevokeKey(at: OnboardedAt.AddHours(3));
        Assert.That(Of<ApiKeyRevokedV2>().Single().KeyId, Is.EqualTo("default"));

        RevokeKey(at: OnboardedAt.AddHours(4), edits: new Dictionary<string, dynamic?> { ["KeyId"] = Of<ApiKeyGeneratedV2>().Single().KeyId });
        Assert.That(Of<ApiKeyRevokedV2>(), Has.Count.EqualTo(2), "the new one, by its own id");
    }

    [Test]
    public void Given_OnboardedIndividual_When_GenerateApiKey_WithALabel_Then_The_Key_Carries_It_Sanitised()
    {
        Onboard();
        GenerateKey(edits: new Dictionary<string, dynamic?> { ["Label"] = "  account page  " });
        Assert.That(Of<ApiKeyGeneratedV2>().Single().KeyLabel, Is.EqualTo("account page"));
    }

    // ── Revoking the key: the account keeps going with none, until the next one ──

    private void RevokeKey(DateTime? at = null, Dictionary<string, dynamic?>? edits = null) =>
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/revoke-api-key.json", edits ?? [], at ?? OnboardedAt.AddHours(2)));

    private Dictionary<string, dynamic?> TheKey(int which = 0) => new() { ["KeyId"] = Of<ApiKeyGeneratedV2>()[which].KeyId };

    [Test]
    public void Given_A_Key_When_RevokeApiKey_Then_ApiKeyRevoked_Once_AndARedeliveryIsANoOp()
    {
        Onboard();
        GenerateKey();

        RevokeKey(edits: TheKey());
        RevokeKey(edits: TheKey());
        RevokeKey(at: OnboardedAt.AddHours(3), edits: TheKey());

        var revoked = Of<ApiKeyRevokedV2>().Single();
        Assert.Multiple(() =>
        {
            Assert.That(revoked.KeyId, Is.EqualTo(Of<ApiKeyGeneratedV2>().Single().KeyId));
            Assert.That(revoked.RevokedAt, Is.EqualTo(OnboardedAt.AddHours(2)), "the envelope's time");
            Assert.That(revoked.Metadata["$correlationId"], Is.EqualTo(TenantId));
            Assert.That(revoked.Metadata["tenant-id"], Is.EqualTo(TenantId));
        });
    }

    [Test]
    public void Given_Two_Keys_When_One_Is_Revoked_Though_A_Later_Key_Crossed_It_Then_It_Goes_And_The_Other_Stands()
    {
        Onboard();
        GenerateKey();
        GenerateKey(at: OnboardedAt.AddHours(5), edits: new Dictionary<string, dynamic?> { ["Hash"] = "a-later-hash" });

        RevokeKey(edits: TheKey());

        Assert.That(Of<ApiKeyRevokedV2>().Single().KeyId, Is.EqualTo(Of<ApiKeyGeneratedV2>()[0].KeyId), "the id says which key, whatever came since");
        RevokeKey(edits: new Dictionary<string, dynamic?> { ["KeyId"] = "no-such-key" });
        Assert.That(Of<ApiKeyRevokedV2>(), Has.Count.EqualTo(1), "an id it does not hold raises nothing");
    }

    [Test]
    public void Given_A_Revoked_Key_When_GenerateApiKey_Later_Then_The_New_Key_Is_Recorded()
    {
        Onboard();
        GenerateKey();
        RevokeKey(edits: TheKey());
        GenerateKey(at: OnboardedAt.AddHours(4), edits: new Dictionary<string, dynamic?> { ["Hash"] = "a-key-after-the-revoke" });
        Assert.That(AccountEvents.Select(e => e.GetType().Name),
            Is.EqualTo(new[] { nameof(IndividualOnboardedV1), nameof(ApiKeyGeneratedV2), nameof(ApiKeyRevokedV2), nameof(ApiKeyGeneratedV2) }));
    }

    [Test]
    public void Given_No_Key_Or_No_Account_Or_A_Closed_One_When_RevokeApiKey_Then_NoEvent_AndTheMessageIsAcked()
    {
        Assert.DoesNotThrow(() => RevokeKey(), "an unknown account: logged and ACKed");
        Onboard();
        RevokeKey();
        GenerateKey();
        Close(at: OnboardedAt.AddHours(3));
        RevokeKey(at: OnboardedAt.AddHours(4), edits: TheKey());
        Assert.That(Of<ApiKeyRevokedV2>(), Is.Empty, "no key to revoke before it, and the close took it after");
    }

    // ── Closing an account: for good, once; nothing of the person's is recorded after it ──

    [Test]
    public void Given_OnboardedIndividual_When_CloseAccount_Then_AccountClosed_Once_AndARedeliveryIsANoOp()
    {
        Onboard();
        GenerateKey();

        Close();
        Close(at: ClosedAt.AddMinutes(1));
        Close();

        Assert.That(AccountEvents.Select(e => e.GetType().Name),
            Is.EqualTo(new[] { nameof(IndividualOnboardedV1), nameof(ApiKeyGeneratedV2), nameof(AccountClosedV1) }), "closed once, whatever is redelivered after");
        var closed = (AccountClosedV1)AccountEvents.Last();
        Assert.Multiple(() =>
        {
            Assert.That(closed.Reason, Is.EqualTo("Closed by its owner"));
            Assert.That(closed.ClosedAt, Is.EqualTo(ClosedAt), "the envelope's time, as every account change");
            Assert.That(closed.Metadata["$correlationId"], Is.EqualTo(TenantId));
            Assert.That(closed.Metadata["tenant-id"], Is.EqualTo(TenantId));
        });
    }

    [Test]
    public void Given_OnboardedIndividual_When_CloseAccount_WithAnUnusableReason_Then_NoneIsRecorded()
    {
        // The aggregate's own guard, behind the schema's: a payload the schema refuses never reaches it, and the guard still holds for one that did.
        _sut = Bare();
        Onboard();
        Close(edits: new Dictionary<string, dynamic?> { ["Reason"] = new string('x', 201) });
        Assert.That(Of<AccountClosedV1>().Single().Reason, Is.Null, "a reason over 200 characters is dropped, the close stands");
    }

    [Test]
    public void Given_NoIndividual_When_CloseAccount_Then_NoEvent_AndTheMessageIsAcked()
    {
        Assert.DoesNotThrow(() => Close(), "nobody waits on a close of an account that never was: logged and ACKed");
        Assert.That(_repo.EventStore, Is.Empty);
    }

    [Test]
    public void Given_ClosedAccount_When_GenerateApiKey_Then_NoKeyIsRecorded()
    {
        Onboard();
        GenerateKey();
        Close();

        GenerateKey(at: ClosedAt.AddMinutes(15), edits: new Dictionary<string, dynamic?> { ["Hash"] = "a-key-minted-after-the-close" });

        Assert.That(Of<ApiKeyGeneratedV2>().Select(e => e.Hash), Is.EqualTo(new[] { "abc123XYZ-hash-value" }), "no key after the close");
        Assert.That(AccountEvents.Last(), Is.TypeOf<AccountClosedV1>());
    }

    [Test]
    public void Given_ClosedAccount_When_AnyMessageArrives_Then_NothingIsRecorded()
    {
        Onboard();
        Close();

        Feedback(ClosedAt.AddMinutes(1));
        AdminReply(ClosedAt.AddMinutes(3));

        Assert.That(AccountEvents.Select(e => e.GetType().Name),
            Is.EqualTo(new[] { nameof(IndividualOnboardedV1), nameof(AccountClosedV1) }), "a closed account takes no message, from the person or from us");
    }

    // ── The billing identity: the entity the invoices name, on either kind of account, set whole and changed whole ──

    [Test]
    public void Given_OnboardedIndividual_When_SetBillingIdentity_Then_BillingIdentitySet_Whole_And_Normalised()
    {
        Onboard();
        SetBilling();

        var evt = Of<BillingIdentitySetV1>().Single();
        Assert.Multiple(() =>
        {
            Assert.That(evt.LegalName, Is.EqualTo("Ada Lovelace"), "a sole trader is invoiced too");
            Assert.That(evt.RegistrationNumber, Is.Null);
            Assert.That(evt.AddressLines, Is.EqualTo(new[] { "12 St James's Square", "London", "SW1Y 4JH" }));
            Assert.That(evt.Country, Is.EqualTo("GB"));
            Assert.That(evt.BillingEmail, Is.EqualTo("ada@example.com"));
            Assert.That((evt.PostalCode, evt.State), Is.EqualTo(((string?)null, (string?)null)), "left out, none");
            Assert.That(evt.SetAt, Is.EqualTo(OnboardedAt.AddHours(2)), "the envelope's time, as every account change");
            Assert.That(evt.Metadata["$correlationId"], Is.EqualTo(TenantId));
            Assert.That(evt.Metadata["tenant-id"], Is.EqualTo(TenantId));
        });
    }

    [Test]
    public void Given_A_Billing_Identity_When_Set_Again_The_Same_Then_Nothing_And_When_Changed_Then_A_New_Whole_One()
    {
        Onboard();
        SetBilling();
        SetBilling(at: OnboardedAt.AddHours(3));
        SetBilling(at: OnboardedAt.AddHours(3), edits: new Dictionary<string, dynamic?> { ["Country"] = "gb", ["BillingEmail"] = "ADA@example.com" });
        Assert.That(Of<BillingIdentitySetV1>(), Has.Count.EqualTo(1), "the same decisions again, however they are written, raise nothing");

        SetBilling(at: OnboardedAt.AddHours(4), edits: new Dictionary<string, dynamic?> { ["LegalName"] = "Lovelace Analytics Ltd", ["RegistrationNumber"] = "GB987654321" });
        var changed = Of<BillingIdentitySetV1>().Last();
        Assert.That(Of<BillingIdentitySetV1>(), Has.Count.EqualTo(2));
        Assert.That((changed.LegalName, changed.RegistrationNumber, changed.Country), Is.EqualTo(("Lovelace Analytics Ltd", "GB987654321", "GB")), "the whole identity as it stands from here");
    }

    [Test]
    public void Given_A_Billing_Identity_When_The_Command_Is_Replayed_Or_Old_Then_Nothing()
    {
        Onboard();
        SetBilling(at: OnboardedAt.AddHours(2));
        SetBilling(at: OnboardedAt.AddHours(2), edits: new Dictionary<string, dynamic?> { ["LegalName"] = "Replayed Ltd" });
        SetBilling(at: OnboardedAt.AddHours(1), edits: new Dictionary<string, dynamic?> { ["LegalName"] = "Older Ltd" });
        Assert.That(Of<BillingIdentitySetV1>().Select(e => e.LegalName), Is.EqualTo(new[] { "Ada Lovelace" }));

        // A key's own arrival advances the clock: a billing identity stamped before it is a replay too.
        GenerateKey(at: OnboardedAt.AddHours(3));
        SetBilling(at: OnboardedAt.AddHours(2.5), edits: new Dictionary<string, dynamic?> { ["LegalName"] = "Crossed Ltd" });
        Assert.That(Of<BillingIdentitySetV1>().Select(e => e.LegalName), Is.EqualTo(new[] { "Ada Lovelace" }));
    }

    [Test]
    public void Given_An_Account_When_SetBillingIdentity_An_Invoice_Could_Not_Carry_Then_Nothing()
    {
        // The aggregate's own guard, behind the schema's: a payload the schema refuses never reaches it, and the guard still holds for one that did.
        _sut = Bare();
        Onboard();
        SetBilling(edits: new Dictionary<string, dynamic?> { ["LegalName"] = "   " });
        SetBilling(edits: new Dictionary<string, dynamic?> { ["AddressLines"] = new List<string>() });
        SetBilling(edits: new Dictionary<string, dynamic?> { ["Country"] = "United Kingdom" });
        SetBilling(edits: new Dictionary<string, dynamic?> { ["BillingEmail"] = "ada" });
        SetBilling(edits: new Dictionary<string, dynamic?> { ["LegalName"] = new string('a', 201) });
        Assert.That(Of<BillingIdentitySetV1>(), Is.Empty);
    }

    [Test]
    public void Given_An_Account_When_SetBillingIdentity_With_A_Postal_Code_And_State_Then_Both_Are_Carried_And_Changing_One_Is_A_New_Identity()
    {
        Onboard();
        var us = new Dictionary<string, dynamic?> { ["AddressLines"] = new List<string> { "1 Market Street", "San Francisco" }, ["Country"] = "us", ["PostalCode"] = " 94105 ", ["State"] = "CA" };
        SetBilling(edits: us);
        SetBilling(at: OnboardedAt.AddHours(3), edits: us);
        SetBilling(at: OnboardedAt.AddHours(4), edits: new Dictionary<string, dynamic?>(us) { ["PostalCode"] = "94103" });

        var set = Of<BillingIdentitySetV1>();
        Assert.Multiple(() =>
        {
            Assert.That(set.Select(e => (e.Country, e.PostalCode, e.State)), Is.EqualTo(new[] { ("US", "94105", "CA"), ("US", "94103", "CA") }),
                "trimmed as every text; the same again raises nothing, another postal code alone does");
            Assert.That(set[0].AddressLines, Is.EqualTo(new[] { "1 Market Street", "San Francisco" }));
        });
    }

    [Test]
    public void Given_An_Account_When_SetBillingIdentity_With_A_Postal_Code_Or_State_It_Could_Not_Carry_Then_Nothing()
    {
        _sut = Bare();
        Onboard();
        SetBilling(edits: new Dictionary<string, dynamic?> { ["PostalCode"] = new string('9', 17) });
        SetBilling(edits: new Dictionary<string, dynamic?> { ["State"] = new string('C', 65) });
        Assert.That(Of<BillingIdentitySetV1>(), Is.Empty);

        SetBilling(edits: new Dictionary<string, dynamic?> { ["PostalCode"] = "  ", ["State"] = "" });
        Assert.That(Of<BillingIdentitySetV1>().Single().PostalCode, Is.Null, "left empty is none, as a registration number");
    }

    [Test]
    public void Given_NoAccount_Or_A_Closed_One_When_SetBillingIdentity_Then_Nothing_And_The_Message_Is_Acked()
    {
        Assert.DoesNotThrow(() => SetBilling());
        Assert.That(_repo.EventStore, Is.Empty);

        Onboard();
        Close();
        SetBilling(at: ClosedAt.AddMinutes(1));
        Assert.That(AccountEvents.Last(), Is.TypeOf<AccountClosedV1>(), "a closed account takes no billing identity");
    }

    private void Stored(string key, long bytes, string upload, DateTime? at = null) =>
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/record-object-stored.json", new Dictionary<string, dynamic?> { ["Key"] = key, ["Bytes"] = bytes, ["Upload"] = upload }, at ?? OnboardedAt.AddHours(3)));
    private void Deleted(string key, string upload = UploadA, DateTime? at = null) =>
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/record-object-deleted.json", new Dictionary<string, dynamic?> { ["Key"] = key, ["Upload"] = upload }, at ?? OnboardedAt.AddHours(4)));

    private void Keep(string key, Dictionary<string, dynamic?> edits, string upload = UploadA, DateTime? at = null)
    {
        edits["Key"] = key;
        edits["Upload"] = upload;
        if (!edits.ContainsKey("Days")) edits["Days"] = null;
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/set-object-keep.json", edits, at ?? OnboardedAt.AddHours(5)));
    }

    private const string UploadA = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private const string UploadB = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
    private const string UploadC = "cccccccccccccccccccccccccccccccc";
    private const string UploadD = "dddddddddddddddddddddddddddddddd";

    [Test]
    public void An_object_stored_is_recorded_once_per_upload_and_a_replaced_key_carries_the_bytes_it_replaced()
    {
        Onboard();
        Stored("data/a.csv", 1000, UploadA);
        Stored("data/a.csv", 1000, UploadA);
        Stored("data/a.csv", 400, UploadB);

        var stored = Of<ObjectStoredV1>();
        Assert.That(stored.Select(e => (e.Key, e.Bytes, e.ReplacedBytes, e.Upload)), Is.EqualTo(new[] { ("data/a.csv", 1000L, 0L, UploadA), ("data/a.csv", 400L, 1000L, UploadB) }));
        Assert.That(stored[0].Metadata["tenant-id"], Is.EqualTo(TenantId));
    }

    [Test]
    public void An_object_deleted_carries_the_bytes_the_account_held_and_only_when_it_held_it()
    {
        Onboard();
        Deleted("data/a.csv");
        Stored("data/a.csv", 1000, UploadA);
        Deleted("data/a.csv");
        Deleted("data/a.csv");
        Assert.That(Of<ObjectDeletedV1>().Select(e => (e.Key, e.Bytes)), Is.EqualTo(new[] { ("data/a.csv", 1000L) }));
    }

    [Test]
    public void Storage_is_not_recorded_for_an_unknown_or_a_closed_account()
    {
        Stored("data/a.csv", 1000, UploadA);
        Assert.That(_repo.EventStore, Is.Empty, "no account");
        Onboard();
        Close();
        Stored("data/a.csv", 1000, UploadA);
        Assert.That(Of<ObjectStoredV1>(), Is.Empty);
    }

    [Test]
    public void The_reason_an_output_failed_is_recorded_once_per_order()
    {
        Onboard();
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/record-output-failure.json", [], OnboardedAt.AddHours(5)));
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/record-output-failure.json", new Dictionary<string, dynamic?> { ["Reason"] = "another" }, OnboardedAt.AddHours(6)));
        Assert.That(Of<OutputFailureRecordedV1>().Select(e => e.Reason), Is.EqualTo(new[] { "the store refused its output" }));
    }

    [Test]
    public void A_delete_of_an_older_upload_after_a_re_store_is_ignored_and_a_close_still_takes_deletions_but_no_store()
    {
        Onboard();
        Stored("data/a.csv", 1000, UploadA);
        Stored("data/a.csv", 400, UploadB);
        Deleted("data/a.csv", UploadA);
        Assert.That(Of<ObjectDeletedV1>(), Is.Empty);
        Close();
        Stored("data/b.csv", 5, "cccccccccccccccccccccccccccccccc");
        Deleted("data/a.csv", UploadB);
        Assert.That(Of<ObjectDeletedV1>().Select(e => (e.Key, e.Bytes)), Is.EqualTo(new[] { ("data/a.csv", 400L) }));
        Assert.That(Of<ObjectStoredV1>(), Has.Count.EqualTo(2));
    }

    [Test]
    public void An_upload_that_asked_how_long_its_object_is_kept_records_it_after_the_store_and_one_stored_again_keeps_none_of_it()
    {
        Onboard();
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/record-object-stored.json", new Dictionary<string, dynamic?> { ["Key"] = "data/a.csv", ["Bytes"] = 10L, ["Upload"] = UploadA, ["KeepDays"] = 7 }, OnboardedAt.AddHours(3)));
        Stored("data/b.csv", 10, UploadB);
        Assert.That(Of<ObjectKeepSetV1>().Select(e => (e.Key, e.Days, e.Until, e.SetAt)), Is.EqualTo(new[] { ("data/a.csv", (int?)7, (DateTime?)null, OnboardedAt.AddHours(3)) }));
        Assert.That(_repo.EventStore.SelectMany(s => s.Value).Select(e => e.GetType().Name), Is.EqualTo(new[] { "IndividualOnboardedV1", "ObjectStoredV1", "ObjectKeepSetV1", "ObjectStoredV1" }));

        Stored("data/a.csv", 20, "cccccccccccccccccccccccccccccccc");
        Keep("data/a.csv", new() { ["Days"] = 7 }, upload: UploadA);
        Assert.That(Of<ObjectKeepSetV1>(), Has.Count.EqualTo(1), "the upload it named was replaced, so the object it meant is gone");
        Keep("data/a.csv", new() { ["Days"] = 7 }, upload: "cccccccccccccccccccccccccccccccc");
        Assert.That(Of<ObjectKeepSetV1>(), Has.Count.EqualTo(2), "the object stored again kept none of the first one's value");
    }

    [Test]
    public void An_objects_own_keep_is_set_changed_and_given_back_and_the_same_value_again_records_nothing()
    {
        Onboard();
        Stored("data/a.csv", 10, UploadA);
        var until = new DateTime(2027, 3, 1, 12, 0, 0, DateTimeKind.Utc);
        var at = OnboardedAt.AddHours(5);
        Keep("data/a.csv", new() { ["Until"] = "2027-03-01T12:00:00Z" }, at: at);
        Keep("data/a.csv", new() { ["Until"] = "2027-03-01T12:00:00Z" }, at: at.AddMinutes(1));
        Keep("data/a.csv", new() { ["Days"] = 0 }, at: at.AddMinutes(2));
        Keep("data/a.csv", new(), at: at.AddMinutes(3));
        Keep("data/a.csv", new(), at: at.AddMinutes(4));
        Keep("data/a.csv", new() { ["Days"] = 3, ["Until"] = "2027-03-01T12:00:00Z" }, at: at.AddMinutes(5));
        Keep("data/nope.csv", new() { ["Days"] = 3 }, at: at.AddMinutes(6));
        Assert.That(Of<ObjectKeepSetV1>().Select(e => (e.Days, e.Until)), Is.EqualTo(new[] { ((int?)null, (DateTime?)until), (0, null), (null, null) }));

        Keep("data/a.csv", new() { ["Days"] = 30 }, at: at.AddMinutes(8));
        Keep("data/a.csv", new() { ["Days"] = 7 }, at: at.AddMinutes(7));
        Keep("data/a.csv", new() { ["Days"] = 7 }, at: at.AddMinutes(8));
        Assert.That(Of<ObjectKeepSetV1>().Select(e => e.Days), Is.EqualTo(new int?[] { null, 0, null, 30 }), "an older command redelivered after a later one never undoes it");

        Close();
        Keep("data/a.csv", new() { ["Days"] = 3 }, at: at.AddMinutes(9));
        Assert.That(Of<ObjectKeepSetV1>(), Has.Count.EqualTo(4), "a closed account's objects are being deleted");
    }

    [Test]
    public void An_object_key_past_256_bytes_is_not_recorded()
    {
        Onboard();
        Bare().Process(Helpers.BuildCloudRequest("./PayloadSamples/record-object-stored.json", new Dictionary<string, dynamic?> { ["Key"] = new string('a', 257) }, OnboardedAt.AddHours(3)));
        Stored(new string('b', 256), 1, UploadA);
        Assert.That(Of<ObjectStoredV1>().Select(e => e.Key.Length), Is.EqualTo(new[] { 256 }));
    }

    private const string Model = "models/synion/full154-epoch-3/";

    private static string? KeyOf(string model, string? file) => model.StartsWith("orders/") ? null : model + (file ?? "config.json");

    private void Tag(string sample, string tag, DateTime at, string model = Model, string anchor = UploadA, Worker? worker = null, string? file = null) =>
        (worker ?? _sut).Process(Helpers.BuildCloudRequest($"./PayloadSamples/{sample}.json", new Dictionary<string, dynamic?> { ["Model"] = model, ["Anchor"] = anchor, ["AnchorKey"] = KeyOf(model, file), ["Tag"] = tag }, at));
    private void Name(string? name, DateTime at, string model = Model, string anchor = UploadA, Worker? worker = null, string? file = null) =>
        (worker ?? _sut).Process(Helpers.BuildCloudRequest("./PayloadSamples/set-model-name.json", new Dictionary<string, dynamic?> { ["Model"] = model, ["Anchor"] = anchor, ["AnchorKey"] = KeyOf(model, file), ["Name"] = name }, at));

    [Test]
    public void A_models_tags_are_added_and_taken_off_once_each_and_an_older_command_never_undoes_a_later_one()
    {
        Onboard();
        Stored(Model + "config.json", 2, UploadA);
        var at = OnboardedAt.AddHours(5);
        Tag("add-model-tag", "synion", at);
        Tag("add-model-tag", "synion", at.AddMinutes(1));
        Tag("add-model-tag", "v5", at.AddMinutes(1));
        Tag("remove-model-tag", "candidate", at.AddMinutes(2));
        Tag("remove-model-tag", "synion", at.AddMinutes(3));
        Tag("remove-model-tag", "synion", at.AddMinutes(4));
        Tag("add-model-tag", "synion", at.AddMinutes(2));
        Assert.That(Of<ModelTagAddedV1>().Select(e => (e.Model, e.Anchor, e.Tag, e.AddedAt)), Is.EqualTo(new[] { (Model, UploadA, "synion", at), (Model, UploadA, "v5", at.AddMinutes(1)) }));
        Assert.That(Of<ModelTagRemovedV1>().Select(e => (e.Tag, e.RemovedAt)), Is.EqualTo(new[] { ("synion", at.AddMinutes(3)) }), "a tag not held is not taken off, and a tag added before it was taken off is a redelivery");
        Tag("add-model-tag", "synion", at.AddMinutes(5));
        Assert.That(Of<ModelTagAddedV1>(), Has.Count.EqualTo(3));
    }

    [Test]
    public void A_model_stored_again_by_another_anchor_starts_with_no_tags_and_no_name()
    {
        Onboard();
        Stored(Model + "config.json", 2, UploadA);
        var at = OnboardedAt.AddHours(5);
        Tag("add-model-tag", "synion", at);
        Name("Full 154", at);
        Stored(Model + "config.json", 2, UploadB, at.AddSeconds(50));
        Tag("remove-model-tag", "synion", at.AddMinutes(1), anchor: UploadB);
        Assert.That(Of<ModelTagRemovedV1>(), Is.Empty, "the model stored again holds no tag to take off");
        Tag("add-model-tag", "synion", at.AddMinutes(1), anchor: UploadB);
        Name("Full 154", at.AddMinutes(1), anchor: UploadB);
        Assert.That(Of<ModelTagAddedV1>().Select(e => e.Anchor), Is.EqualTo(new[] { UploadA, UploadB }));
        Assert.That(Of<ModelNameSetV1>().Select(e => e.Anchor), Is.EqualTo(new[] { UploadA, UploadB }));

        Tag("add-model-tag", "late", at.AddSeconds(30));
        Name("Late", at.AddMinutes(2));
        Tag("add-model-tag", "late", at.AddMinutes(2));
        Tag("add-model-tag", "late", at.AddMinutes(2), model: "models/elsewhere/", anchor: UploadB);
        Tag("add-model-tag", "late", at.AddMinutes(2), model: "orders/o-1/", anchor: "o-2");
        Assert.That(Of<ModelTagAddedV1>().Select(e => e.Anchor), Is.EqualTo(new[] { UploadA, UploadB }),
            "a command for the upload the folder no longer holds records nothing, however late it is stamped, nor one for an upload or order of another folder");
        Assert.That(Of<ModelNameSetV1>(), Has.Count.EqualTo(2));
        Tag("add-model-tag", "synion", at.AddMinutes(2), anchor: UploadB);
        Assert.That(Of<ModelTagAddedV1>(), Has.Count.EqualTo(2), "and what the model stored since holds stands");
    }

    [Test]
    public void An_anchor_counts_only_while_its_file_holds_its_upload_and_over_another_only_once_that_one_is_gone_or_older()
    {
        Onboard();
        const string partial = "models/partial/";
        Stored(partial + "config.json", 2, UploadA, OnboardedAt.AddHours(3));
        Stored(partial + "weights.bin", 2, UploadA, OnboardedAt.AddHours(3));
        var at = OnboardedAt.AddHours(5);
        Tag("add-model-tag", "a", at, model: partial);
        Stored(partial + "config.json", 2, UploadB, at.AddMinutes(1));
        Tag("add-model-tag", "b", at.AddMinutes(2), model: partial, anchor: UploadB);
        Tag("add-model-tag", "late", at.AddMinutes(3), model: partial);
        Tag("add-model-tag", "late", at.AddMinutes(3), model: partial, file: "weights.bin");
        Assert.That(Of<ModelTagAddedV1>().Select(e => e.Tag), Is.EqualTo(new[] { "a", "b" }), "a file of the upload left beside the one stored again is not its anchor");

        const string results = "models/results-first/";
        Stored(results + "results.md", 2, UploadC, OnboardedAt.AddHours(3));
        Tag("add-model-tag", "r", at.AddMinutes(4), model: results, anchor: UploadC, file: "results.md");
        Stored(results + "config.json", 2, UploadD, at.AddMinutes(5));
        Tag("add-model-tag", "m", at.AddMinutes(6), model: results, anchor: UploadD);
        Tag("add-model-tag", "late", at.AddMinutes(7), model: results, anchor: UploadC, file: "results.md");
        Assert.That(Of<ModelTagAddedV1>().Select(e => e.Tag), Is.EqualTo(new[] { "a", "b", "r", "m" }), "results.md stored before the model file anchors it no more, however late a command for it is stamped");

        Deleted(results + "config.json", UploadD, at.AddMinutes(8));
        Tag("add-model-tag", "back", at.AddMinutes(9), model: results, anchor: UploadC, file: "results.md");
        Assert.That(Of<ModelTagAddedV1>().Select(e => (e.Tag, e.AnchorKey)).Last(), Is.EqualTo(("back", results + "results.md")), "once the model file is gone, results.md anchors it again");
        Tag("add-model-tag", "x", at.AddMinutes(9), model: results, anchor: UploadC, file: "nope.md");
        Tag("add-model-tag", "x", at.AddMinutes(9), model: results, anchor: UploadC, file: "../results.md");
        Assert.That(Of<ModelTagAddedV1>().Last().Tag, Is.EqualTo("back"), "an anchor's file is one the folder holds directly");
    }

    [Test]
    public void A_model_holds_at_most_16_tags_and_a_bad_tag_model_or_anchor_records_nothing()
    {
        Onboard();
        Stored(Model + "config.json", 2, UploadA);
        var at = OnboardedAt.AddHours(5);
        for (var i = 0; i < 17; i++) Tag("add-model-tag", $"t{i}", at.AddSeconds(i));
        Assert.That(Of<ModelTagAddedV1>(), Has.Count.EqualTo(16));
        Tag("remove-model-tag", "t0", at.AddMinutes(1));
        Tag("add-model-tag", "t16", at.AddMinutes(2));
        Assert.That(Of<ModelTagAddedV1>(), Has.Count.EqualTo(17), "one taken off leaves room for another");
        Tag("add-model-tag", "hidden", at.AddMinutes(2).AddSeconds(1));
        Assert.That(Of<ModelTagAddedV1>().Last().Tag, Is.EqualTo("hidden"), "hidden does not count, so a model of 16 tags can be hidden");
        Tag("add-model-tag", "t17", at.AddMinutes(2).AddSeconds(2));
        Assert.That(Of<ModelTagAddedV1>(), Has.Count.EqualTo(18), "nor does it give room for a 17th");

        var bare = Bare();
        foreach (var tag in new[] { "Synion", "a=b", "a:b", "", new string('a', 33), "with space", "v5\n" }) Tag("add-model-tag", tag, at.AddMinutes(3), model: "models/x/", worker: bare);
        foreach (var model in new[] { "models/x", "/models/x/", "models//x/", "models/../x/", "models\\x/", "/" }) Tag("add-model-tag", "ok", at.AddMinutes(3), model: model, worker: bare);
        Tag("add-model-tag", "ok", at.AddMinutes(3), model: "models/x/", anchor: "", worker: bare);
        Name(new string('n', 81), at.AddMinutes(3), model: "models/x/", worker: bare);
        Assert.That(Of<ModelTagAddedV1>(), Has.Count.EqualTo(18));
        Assert.That(Of<ModelNameSetV1>(), Is.Empty);
        Tag("add-model-tag", new string('a', 32), at.AddMinutes(3), model: "orders/o-1/", anchor: "o-1", worker: bare);
        Assert.That(Of<ModelTagAddedV1>(), Has.Count.EqualTo(19));
    }

    [Test]
    public void A_models_name_is_set_given_back_and_recorded_given_back_even_when_none_was_set()
    {
        Onboard();
        Stored(Model + "config.json", 2, UploadA);
        var at = OnboardedAt.AddHours(5);
        Name(null, at);
        Name("  ", at.AddMinutes(1));
        Name("  Full 154\u0007 ", at.AddMinutes(2));
        Name("Full 154", at.AddMinutes(3));
        Name("Other", at.AddMinutes(1));
        Name(null, at.AddMinutes(4));
        Assert.That(Of<ModelNameSetV1>().Select(e => (e.Name, e.SetAt)), Is.EqualTo(new[] { ((string?)null, at), ("Full 154", at.AddMinutes(2)), (null, at.AddMinutes(4)) }),
            "none stands over a name the market held for one of its files, so it is recorded first time too");
    }

    [Test]
    public void A_closed_or_unknown_account_takes_no_tag_and_no_name()
    {
        Tag("add-model-tag", "synion", OnboardedAt.AddHours(5));
        Assert.That(_repo.EventStore, Is.Empty);
        Onboard();
        Close();
        Tag("add-model-tag", "synion", ClosedAt.AddHours(1));
        Name("Full", ClosedAt.AddHours(1));
        Assert.That(Of<ModelTagAddedV1>(), Is.Empty);
        Assert.That(Of<ModelNameSetV1>(), Is.Empty);
    }
}
