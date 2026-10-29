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
    private const string OrganisationId = "7c1e2d3f-4a5b-4c6d-8e9f-0a1b2c3d4e5f";
    private static readonly DateTime CreatedAt = new(2026, 10, 23, 9, 0, 0, DateTimeKind.Utc);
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
    private void Reply(DateTime at, Dictionary<string, dynamic?>? edits = null) =>
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/post-support-reply-1_0.json", edits ?? [], at));
    private void AdminReply(DateTime at, Dictionary<string, dynamic?>? edits = null) =>
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/submit-support-reply.json", edits ?? [], at));
    private void GenerateKey(DateTime? at = null, Dictionary<string, dynamic?>? edits = null) =>
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/generate-api-key.json", edits ?? [], at ?? OnboardedAt.AddHours(1)));
    private void Close(DateTime? at = null, Dictionary<string, dynamic?>? edits = null) =>
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/close-account.json", edits ?? [], at ?? ClosedAt));

    private void CreateOrganisation(Dictionary<string, dynamic?>? edits = null, DateTime? at = null) =>
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/create-organisation.json", edits ?? [], at ?? CreatedAt));
    private void SetBilling(DateTime? at = null, Dictionary<string, dynamic?>? edits = null) =>
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/set-billing-identity.json", edits ?? [], at ?? OnboardedAt.AddHours(2)));

    private List<Evento.Event> AccountEvents => _repo.EventStore.TryGetValue(TenantId, out var e) ? e : [];
    private List<Evento.Event> OrganisationEvents => _repo.EventStore.TryGetValue(OrganisationId, out var e) ? e : [];
    private List<T> Of<T>() => AccountEvents.OfType<T>().ToList();
    private List<T> OfOrganisation<T>() => OrganisationEvents.OfType<T>().ToList();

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

    // ── The support thread: the person's messages and our answers, two timelines on one stream ──

    [Test]
    public void Given_OnboardedIndividual_When_SubmitFeedback_Then_FeedbackSubmitted_WithMessagePageAndEmail()
    {
        Onboard();
        Feedback(OnboardedAt.AddMinutes(5));

        var evt = Of<FeedbackSubmittedV1>().Single();
        Assert.Multiple(() =>
        {
            Assert.That(evt.FeedbackId, Is.EqualTo("0a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d"));
            Assert.That(evt.Message, Is.EqualTo("Could the usage page show the seconds each job ran, not only the total?"));
            Assert.That(evt.Page, Is.EqualTo("/tenants/CORR-PORT-001/usage"));
            Assert.That(evt.Email, Is.EqualTo("ada@example.com"), "carried so projections never join");
        });
    }

    [Test]
    public void Given_OnboardedIndividual_When_SubmitFeedback_Twice_Then_TwoFeedbackEvents()
    {
        Onboard();
        Feedback(new DateTime(2025, 7, 1, 10, 0, 0, DateTimeKind.Utc));
        Feedback(new DateTime(2025, 7, 1, 11, 0, 0, DateTimeKind.Utc));
        Assert.That(Of<FeedbackSubmittedV1>(), Has.Count.EqualTo(2), "feedback is append-only: every NEW submission is recorded");
    }

    [Test]
    public void Given_OnboardedIndividual_When_SubmitFeedback_IsReplayedOrOld_Then_NoSecondEvent()
    {
        Onboard();
        Feedback(new DateTime(2025, 7, 1, 10, 0, 0, DateTimeKind.Utc));
        Feedback(new DateTime(2025, 7, 1, 10, 0, 0, DateTimeKind.Utc));
        Feedback(new DateTime(2025, 7, 1, 9, 0, 0, DateTimeKind.Utc));
        Assert.That(Of<FeedbackSubmittedV1>(), Has.Count.EqualTo(1), "an exact replay and an older command are both dropped");
    }

    [Test]
    public void Given_OnboardedIndividual_When_SubmitFeedback_WithBlankOrOverlongMessage_Then_NoEvent()
    {
        // The aggregate's own guard, behind the schema's: a payload the schema refuses never reaches it, and the guard still holds for one that did.
        _sut = Bare();
        Onboard();
        Feedback(new DateTime(2025, 7, 1, 0, 0, 0, DateTimeKind.Utc), new Dictionary<string, dynamic?> { ["Message"] = "   " });
        Feedback(new DateTime(2025, 7, 1, 0, 1, 0, DateTimeKind.Utc), new Dictionary<string, dynamic?> { ["Message"] = new string('x', 4001) });
        Assert.That(Of<FeedbackSubmittedV1>(), Is.Empty);
    }

    [Test]
    public void Given_OnboardedIndividual_When_PostSupportReply_Then_SupportReplyPosted_WithAuthorAndUserEmail()
    {
        Onboard();
        Reply(OnboardedAt.AddMinutes(30));

        var evt = Of<SupportReplyPostedV1>().Single();
        Assert.Multiple(() =>
        {
            Assert.That(evt.ReplyId, Is.EqualTo("9f8e7d6c-5b4a-4938-8271-6d5c4b3a2f1e"));
            Assert.That(evt.Message, Does.StartWith("Seconds per job"));
            Assert.That(evt.AuthorEmail, Is.EqualTo("support@example.com"));
            Assert.That(evt.Email, Is.EqualTo("ada@example.com"), "the USER's email, enriched from the stream so projections never join");
        });
    }

    [Test]
    public void Given_NoIndividual_When_PostSupportReply_Then_CommandIsRejected()
    {
        // A reply addressed to someone who was never onboarded cannot be attached to anything. The Worker's GetById
        // throws before the aggregate is reached, so the message goes to the DLQ rather than being swallowed: a human
        // (the administrator who wrote the reply) is waiting on the outcome.
        Assert.Throws<Evento.AggregateNotFoundException>(() => Reply(OnboardedAt));
        Assert.That(_repo.EventStore, Is.Empty);
    }

    [Test]
    public void Given_OnboardedIndividual_When_PostSupportReply_IsReplayedOrOld_Then_NoSecondEvent()
    {
        Onboard();
        Reply(new DateTime(2025, 7, 1, 10, 0, 0, DateTimeKind.Utc));
        Reply(new DateTime(2025, 7, 1, 10, 0, 0, DateTimeKind.Utc));
        Reply(new DateTime(2025, 7, 1, 9, 0, 0, DateTimeKind.Utc));
        Assert.That(Of<SupportReplyPostedV1>(), Has.Count.EqualTo(1));
    }

    [Test]
    public void Given_OnboardedIndividual_When_FeedbackAndReplyInterleave_Then_BothTimelinesAdvanceIndependently()
    {
        Onboard();
        // The replay guards are per side: a reply stamped between two user messages suppresses neither of them, nor itself.
        Feedback(new DateTime(2025, 7, 1, 10, 0, 0, DateTimeKind.Utc));
        Reply(new DateTime(2025, 7, 1, 10, 5, 0, DateTimeKind.Utc));
        Feedback(new DateTime(2025, 7, 1, 10, 9, 0, DateTimeKind.Utc));
        Assert.That(Of<FeedbackSubmittedV1>(), Has.Count.EqualTo(2));
        Assert.That(Of<SupportReplyPostedV1>(), Has.Count.EqualTo(1));
    }

    [Test]
    public void Given_OnboardedIndividual_When_PostSupportReply_WithBlankMessage_Then_NoEvent()
    {
        // The aggregate's own guard, behind the schema's: a payload the schema refuses never reaches it, and the guard still holds for one that did.
        _sut = Bare();
        Onboard();
        Reply(new DateTime(2025, 7, 1, 0, 0, 0, DateTimeKind.Utc), new Dictionary<string, dynamic?> { ["Message"] = "   " });
        Assert.That(Of<SupportReplyPostedV1>(), Is.Empty);
    }

    [Test]
    public void Given_OnboardedIndividual_When_SubmitSupportReply_Then_SupportReplyPostedV2_NamesTheAdministrator_OnTheOneReplyTimeline()
    {
        Onboard();
        Feedback(new DateTime(2025, 7, 1, 10, 0, 0, DateTimeKind.Utc));

        // An administrator answers as themselves at 10:05: V2 names who answered; V1 (the platform credential's) is not raised for it
        AdminReply(new DateTime(2025, 7, 1, 10, 5, 0, DateTimeKind.Utc));
        var evt = Of<SupportReplyPostedV2>().Single();
        Assert.Multiple(() =>
        {
            Assert.That(evt.ReplyId, Is.EqualTo("aaaaaaaa-0000-4000-8000-00000000f004"));
            Assert.That(evt.Message, Does.StartWith("Seconds per job"));
            Assert.That(evt.AuthorId, Is.EqualTo("9a1b2c3d-0000-4000-8000-00000000ad01"), "which administrator answered, as the edge bound it");
            Assert.That(evt.AuthorEmail, Is.EqualTo("admin@example.com"));
            Assert.That(evt.Email, Is.EqualTo("ada@example.com"), "the USER's email, as on V1");
            Assert.That(evt.Metadata["$correlationId"], Is.EqualTo(TenantId), "the stream is the person's, never the administrator's");
        });
        Assert.That(Of<SupportReplyPostedV1>(), Is.Empty, "the platform's event is not raised for the administrator's answer");

        // A redelivered answer is not posted twice
        AdminReply(new DateTime(2025, 7, 1, 10, 5, 0, DateTimeKind.Utc));
        Assert.That(Of<SupportReplyPostedV2>(), Has.Count.EqualTo(1));

        // The platform's reply stamped BEFORE the administrator's: one reply timeline, so it is a replay and lands nothing
        Reply(new DateTime(2025, 7, 1, 10, 3, 0, DateTimeKind.Utc));
        Assert.That(Of<SupportReplyPostedV1>(), Is.Empty, "the two kinds of answer keep ONE reply timeline");
        Reply(new DateTime(2025, 7, 1, 10, 8, 0, DateTimeKind.Utc));
        Assert.That(Of<SupportReplyPostedV1>(), Has.Count.EqualTo(1), "a later one lands");

        // An answer that names no administrator is refused, never recorded as nobody's: by the schema first, and by the aggregate's own guard behind it
        Assert.That(Assert.Throws<ArgumentException>(() => AdminReply(new DateTime(2025, 7, 1, 10, 9, 0, DateTimeKind.Utc),
            new Dictionary<string, dynamic?> { ["ReplyId"] = "aaaaaaaa-0000-4000-8000-00000000f005", ["AuthorId"] = "  " }))!.Message, Does.Contain("AuthorId"));
        Bare().Process(Helpers.BuildCloudRequest("./PayloadSamples/submit-support-reply.json",
            new Dictionary<string, dynamic?> { ["ReplyId"] = "aaaaaaaa-0000-4000-8000-00000000f005", ["AuthorId"] = "  " }, new DateTime(2025, 7, 1, 10, 9, 0, DateTimeKind.Utc)));
        Assert.That(Of<SupportReplyPostedV2>(), Has.Count.EqualTo(1));

        // The person writes again after the answers: their timeline is their own
        Feedback(new DateTime(2025, 7, 1, 10, 10, 0, DateTimeKind.Utc),
            new Dictionary<string, dynamic?> { ["FeedbackId"] = "0a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4e", ["Message"] = "Seen, thanks." });
        Assert.That(Of<FeedbackSubmittedV1>(), Has.Count.EqualTo(2));
    }

    [Test]
    public void Given_NoIndividual_When_SubmitSupportReply_Then_CommandIsRejected()
    {
        // As for PostSupportReply: an administrator is waiting on the outcome, so an unknown account is a DLQ entry, not silence.
        Assert.Throws<Evento.AggregateNotFoundException>(() => AdminReply(OnboardedAt));
        Assert.That(_repo.EventStore, Is.Empty);
    }

    // ── The key: one, minted on the account page, replaced by the next ──

    [Test]
    public void Given_OnboardedIndividual_When_GenerateApiKey_Then_ApiKeyGenerated_OnTheAccountStream()
    {
        Onboard();
        GenerateKey();

        var evt = Of<ApiKeyGeneratedV1>().Single();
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
    public void Given_OnboardedIndividual_When_GenerateApiKey_IsReplayedOrOld_Then_NoSecondKey()
    {
        Onboard();
        GenerateKey();
        GenerateKey();
        GenerateKey(at: OnboardedAt.AddMinutes(30));
        Assert.That(Of<ApiKeyGeneratedV1>(), Has.Count.EqualTo(1), "a replay (same stamp) and an older command record no key");

        GenerateKey(at: OnboardedAt.AddHours(2), edits: new Dictionary<string, dynamic?> { ["Hash"] = "a-second-hash" });
        Assert.That(Of<ApiKeyGeneratedV1>().Select(e => e.Hash), Is.EqualTo(new[] { "abc123XYZ-hash-value", "a-second-hash" }), "a later one replaces the key");
    }

    [Test]
    public void Given_OnboardedIndividual_When_GenerateApiKey_WithALabel_Then_The_Key_Carries_It_Sanitised()
    {
        Onboard();
        GenerateKey(edits: new Dictionary<string, dynamic?> { ["Label"] = "  account page  " });
        Assert.That(Of<ApiKeyGeneratedV1>().Single().KeyLabel, Is.EqualTo("account page"));
    }

    // ── Revoking the key: the account keeps going with none, until the next one ──

    private void RevokeKey(DateTime? at = null, Dictionary<string, dynamic?>? edits = null) =>
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/revoke-api-key.json", edits ?? [], at ?? OnboardedAt.AddHours(2)));

    [Test]
    public void Given_A_Key_When_RevokeApiKey_Then_ApiKeyRevoked_Once_AndARedeliveryIsANoOp()
    {
        Onboard();
        GenerateKey();

        RevokeKey();
        RevokeKey();
        RevokeKey(at: OnboardedAt.AddHours(3));

        var revoked = Of<ApiKeyRevokedV1>().Single();
        Assert.Multiple(() =>
        {
            Assert.That(revoked.RevokedAt, Is.EqualTo(OnboardedAt.AddHours(2)), "the envelope's time");
            Assert.That(revoked.Metadata["$correlationId"], Is.EqualTo(TenantId));
            Assert.That(revoked.Metadata["tenant-id"], Is.EqualTo(TenantId));
        });
    }

    [Test]
    public void Given_A_Key_When_A_RevokeApiKey_Stamped_Before_It_Arrives_Then_The_Key_Stands()
    {
        Onboard();
        GenerateKey();
        RevokeKey(at: OnboardedAt.AddMinutes(30));
        Assert.That(Of<ApiKeyRevokedV1>(), Is.Empty, "a revoke sent before the key was minted is not about this key");
    }

    [Test]
    public void Given_A_Revoked_Key_When_GenerateApiKey_Later_Then_The_New_Key_Is_Recorded()
    {
        Onboard();
        GenerateKey();
        RevokeKey();
        GenerateKey(at: OnboardedAt.AddHours(4), edits: new Dictionary<string, dynamic?> { ["Hash"] = "a-key-after-the-revoke" });
        Assert.That(AccountEvents.Select(e => e.GetType().Name),
            Is.EqualTo(new[] { nameof(IndividualOnboardedV1), nameof(ApiKeyGeneratedV1), nameof(ApiKeyRevokedV1), nameof(ApiKeyGeneratedV1) }));
    }

    [Test]
    public void Given_No_Key_Or_No_Account_Or_A_Closed_One_When_RevokeApiKey_Then_NoEvent_AndTheMessageIsAcked()
    {
        Assert.DoesNotThrow(() => RevokeKey(), "an unknown account: logged and ACKed");
        Onboard();
        RevokeKey();
        GenerateKey();
        Close(at: OnboardedAt.AddHours(3));
        RevokeKey(at: OnboardedAt.AddHours(4));
        Assert.That(Of<ApiKeyRevokedV1>(), Is.Empty, "no key to revoke before it, and the close took it after");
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
            Is.EqualTo(new[] { nameof(IndividualOnboardedV1), nameof(ApiKeyGeneratedV1), nameof(AccountClosedV1) }), "closed once, whatever is redelivered after");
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

        Assert.That(Of<ApiKeyGeneratedV1>().Select(e => e.Hash), Is.EqualTo(new[] { "abc123XYZ-hash-value" }), "no key after the close");
        Assert.That(AccountEvents.Last(), Is.TypeOf<AccountClosedV1>());
    }

    [Test]
    public void Given_ClosedAccount_When_AnyMessageArrives_Then_NothingIsRecorded()
    {
        Onboard();
        Close();

        Feedback(ClosedAt.AddMinutes(1));
        Reply(ClosedAt.AddMinutes(2));
        AdminReply(ClosedAt.AddMinutes(3));

        Assert.That(AccountEvents.Select(e => e.GetType().Name),
            Is.EqualTo(new[] { nameof(IndividualOnboardedV1), nameof(AccountClosedV1) }), "a closed account takes no message, from the person or from us");
    }

    // ── An organisation: a tenant of its own, under the id the platform minted, with its owner and the entity its invoices name ──

    [Test]
    public void Given_CreateOrganisation_Then_Its_Account_Opens_With_Its_Owner_And_The_Billing_Identity_Normalised()
    {
        Onboard();
        CreateOrganisation();

        var evt = OrganisationEvents.Single() as OrganisationOnboardedV1;
        Assert.That(evt, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(evt!.Name, Is.EqualTo("Acme Robotics"));
            Assert.That(evt.OwnerId, Is.EqualTo(TenantId), "the creator's own account is the first owner");
            Assert.That(evt.CreatedAt, Is.EqualTo(CreatedAt));
            Assert.That(evt.LegalName, Is.EqualTo("Acme Robotics Ltd"));
            Assert.That(evt.RegistrationNumber, Is.EqualTo("GB123456789"));
            Assert.That(evt.AddressLines, Is.EqualTo(new[] { "1 Foundry Lane", "Sheffield", "S1 2AB" }));
            Assert.That(evt.Country, Is.EqualTo("GB"), "ISO 3166-1 alpha-2, upper case");
            Assert.That(evt.BillingEmail, Is.EqualTo("invoices@acme.example"), "lower case");
            Assert.That(evt.Metadata["$correlationId"], Is.EqualTo(OrganisationId), "the organisation's own stream");
            Assert.That(evt.Metadata["tenant-id"], Is.EqualTo(OrganisationId), "the organisation's partition, whatever route it came in on");
        });
        Assert.That(AccountEvents, Has.Count.EqualTo(1), "nothing lands on the creator's own stream");
    }

    [Test]
    public void Given_CreateOrganisation_Redelivered_Then_It_Opens_Once()
    {
        CreateOrganisation();
        CreateOrganisation();
        CreateOrganisation(at: CreatedAt.AddMinutes(5), edits: new Dictionary<string, dynamic?> { ["Name"] = "Acme Robotics (again)" });
        Assert.That(OrganisationEvents, Has.Count.EqualTo(1));
    }

    [Test]
    public void Given_CreateOrganisation_With_The_Id_Written_In_Upper_Case_Then_The_Stream_Is_Its_Canonical_Lower_Case()
    {
        CreateOrganisation(new Dictionary<string, dynamic?> { ["CorrelationId"] = OrganisationId.ToUpperInvariant() });
        Assert.That(OrganisationEvents, Has.Count.EqualTo(1));
        Assert.That(_repo.EventStore.Keys, Is.EqualTo(new[] { OrganisationId }));
    }

    [Test]
    public void Given_CreateOrganisation_With_An_Id_The_Platform_Did_Not_Mint_Then_It_Is_Refused_By_Name()
    {
        // The schema refuses what is not a UUID; the mapper refuses the empty UUID and a missing id. Each names the field: there is no stream to put it on.
        foreach (var id in new dynamic?[] { "acme", "", Guid.Empty.ToString(), null })
        {
            var refusal = Assert.Throws<ArgumentException>(() => CreateOrganisation(new Dictionary<string, dynamic?> { ["CorrelationId"] = id }), $"id {id ?? "null"}");
            Assert.That(refusal!.Message, Does.Contain("CorrelationId"));
        }
        Assert.That(_repo.EventStore, Is.Empty);
    }

    [Test]
    public void Given_CreateOrganisation_Over_An_Account_That_Holds_The_Id_Then_It_Takes_Nothing_Over()
    {
        Onboard(new Dictionary<string, dynamic?> { ["UserId"] = OrganisationId });
        CreateOrganisation();
        Assert.That(OrganisationEvents.Select(e => e.GetType().Name), Is.EqualTo(new[] { nameof(IndividualOnboardedV1) }), "the person's account stands; the organisation is not opened over it");
    }

    [Test]
    public void Given_CreateOrganisation_Without_A_Usable_Name_Or_Creator_Then_Nothing_Opens()
    {
        // The aggregate's own guard, behind the schema's: a payload the schema refuses never reaches it, and the guard still holds for one that did.
        _sut = Bare();
        CreateOrganisation(new Dictionary<string, dynamic?> { ["Name"] = "   " });
        CreateOrganisation(new Dictionary<string, dynamic?> { ["Name"] = new string('n', 81) });
        CreateOrganisation(new Dictionary<string, dynamic?> { ["TenantId"] = "" });
        Assert.That(_repo.EventStore, Is.Empty);
    }

    [Test]
    public void Given_CreateOrganisation_With_A_Billing_Identity_An_Invoice_Could_Not_Carry_Then_Nothing_Opens()
    {
        // The aggregate's own guard, behind the schema's: a payload the schema refuses never reaches it, and the guard still holds for one that did.
        _sut = Bare();
        CreateOrganisation(new Dictionary<string, dynamic?> { ["LegalName"] = "" });
        CreateOrganisation(new Dictionary<string, dynamic?> { ["AddressLines"] = new List<string>() });
        CreateOrganisation(new Dictionary<string, dynamic?> { ["AddressLines"] = new List<string> { "1", "2", "3", "4", "5", "6" } });
        CreateOrganisation(new Dictionary<string, dynamic?> { ["AddressLines"] = new List<string> { "1 Foundry Lane", "  " } });
        CreateOrganisation(new Dictionary<string, dynamic?> { ["Country"] = "GBR" });
        CreateOrganisation(new Dictionary<string, dynamic?> { ["Country"] = "" });
        CreateOrganisation(new Dictionary<string, dynamic?> { ["BillingEmail"] = "invoices at acme" });
        CreateOrganisation(new Dictionary<string, dynamic?> { ["RegistrationNumber"] = "\u0007\u0008" });
        Assert.That(_repo.EventStore, Is.Empty, "no legal name, no or too many or an unusable address line, a country that is not two letters, an email that is not one, an unusable number");
    }

    [Test]
    public void Given_CreateOrganisation_Without_A_Registration_Number_Then_It_Opens_With_None()
    {
        CreateOrganisation(new Dictionary<string, dynamic?> { ["RegistrationNumber"] = null });
        // A blank number is the schema's refusal; one that reached the aggregate regardless is treated as none.
        Bare().Process(Helpers.BuildCloudRequest("./PayloadSamples/create-organisation.json",
            new Dictionary<string, dynamic?> { ["CorrelationId"] = "7c1e2d3f-4a5b-4c6d-8e9f-0a1b2c3d4e60", ["RegistrationNumber"] = "  " }, CreatedAt));
        Assert.That(_repo.EventStore.Values.SelectMany(e => e).OfType<OrganisationOnboardedV1>().Select(e => e.RegistrationNumber), Is.EqualTo(new string?[] { null, null }), "a sole trader has none");
    }

    [Test]
    public void Given_An_Organisation_When_GenerateApiKey_Or_A_Claimed_Registration_Then_No_Key_Lands_On_It_In_This_Slice()
    {
        CreateOrganisation();
        GenerateKey(at: CreatedAt.AddMinutes(1), edits: new Dictionary<string, dynamic?> { ["TenantId"] = OrganisationId });
        Assert.That(OfOrganisation<ApiKeyGeneratedV1>(), Is.Empty, "an organisation takes no key through this command: its own are minted with role ids");

        // An agent's registration approved for the organisation completes with nothing to redeem (the registration's window is the platform clock's).
        var later = new Worker(_repo, new WorkerOptions { UtcNow = () => CreatedAt.AddMinutes(2), MintUserCode = () => "CDFGHJKM" }, NullLogger.Instance, SchemaCatalogue.FromDirectory());
        later.Process(Helpers.BuildCloudRequest("./PayloadSamples/request-registration.json", [], CreatedAt.AddMinutes(2)));
        later.Process(Helpers.BuildCloudRequest("./PayloadSamples/approve-registration.json", new Dictionary<string, dynamic?> { ["TenantId"] = OrganisationId }, CreatedAt.AddMinutes(3)));
        later.Process(Helpers.BuildCloudRequest("./PayloadSamples/claim-registration.json", new Dictionary<string, dynamic?> { ["TenantId"] = OrganisationId }, CreatedAt.AddMinutes(4)));
        Assert.That(OfOrganisation<ApiKeyGeneratedV1>(), Is.Empty);
        Assert.That(_repo.EventStore["9d2f7b1e-3c4a-4e5f-8a6b-7c8d9e0f1a2b"].Last(), Is.TypeOf<RegistrationClaimedV1>());
    }

    [Test]
    public void Given_An_Organisation_When_CloseAccount_Then_It_Closes_Once_For_Good()
    {
        CreateOrganisation();
        Close(at: CreatedAt.AddDays(1), edits: new Dictionary<string, dynamic?> { ["TenantId"] = OrganisationId });
        Close(at: CreatedAt.AddDays(2), edits: new Dictionary<string, dynamic?> { ["TenantId"] = OrganisationId });

        Assert.That(OrganisationEvents.Select(e => e.GetType().Name), Is.EqualTo(new[] { nameof(OrganisationOnboardedV1), nameof(AccountClosedV1) }));
        Assert.That(((AccountClosedV1)OrganisationEvents.Last()).ClosedAt, Is.EqualTo(CreatedAt.AddDays(1)));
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

        // Every account change advances its clock: a key stamped before the billing identity was set is a replay too.
        GenerateKey(at: OnboardedAt.AddHours(1));
        Assert.That(Of<ApiKeyGeneratedV1>(), Is.Empty);
        GenerateKey(at: OnboardedAt.AddHours(3));
        Assert.That(Of<ApiKeyGeneratedV1>(), Has.Count.EqualTo(1));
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
    public void Given_NoAccount_Or_A_Closed_One_When_SetBillingIdentity_Then_Nothing_And_The_Message_Is_Acked()
    {
        Assert.DoesNotThrow(() => SetBilling());
        Assert.That(_repo.EventStore, Is.Empty);

        Onboard();
        Close();
        SetBilling(at: ClosedAt.AddMinutes(1));
        Assert.That(AccountEvents.Last(), Is.TypeOf<AccountClosedV1>(), "a closed account takes no billing identity");
    }

    [Test]
    public void Given_An_Organisation_When_SetBillingIdentity_Then_It_Changes_The_One_It_Was_Created_With()
    {
        CreateOrganisation();
        var asCreated = new Dictionary<string, dynamic?>
        {
            ["TenantId"] = OrganisationId, ["LegalName"] = "Acme Robotics Ltd", ["RegistrationNumber"] = "GB123456789",
            ["AddressLines"] = new List<string> { "1 Foundry Lane", "Sheffield", "S1 2AB" }, ["Country"] = "GB", ["BillingEmail"] = "invoices@acme.example"
        };
        SetBilling(at: CreatedAt.AddHours(1), edits: asCreated);
        Assert.That(OfOrganisation<BillingIdentitySetV1>(), Is.Empty, "the identity it was created with, again: nothing");

        var moved = new Dictionary<string, dynamic?>(asCreated) { ["AddressLines"] = new List<string> { "2 Foundry Lane", "Sheffield", "S1 2AB" }, ["BillingEmail"] = "accounts@acme.example" };
        SetBilling(at: CreatedAt.AddHours(2), edits: moved);
        var evt = OfOrganisation<BillingIdentitySetV1>().Single();
        Assert.That((evt.LegalName, evt.AddressLines[0], evt.BillingEmail), Is.EqualTo(("Acme Robotics Ltd", "2 Foundry Lane", "accounts@acme.example")));

        var rebuilt = _repo.GetById<Domain.Aggregates.ManagingAccount>(OrganisationId);
        Assert.That(rebuilt.AggregateId, Is.EqualTo(OrganisationId));
        SetBilling(at: CreatedAt.AddHours(3), edits: moved);
        Assert.That(OfOrganisation<BillingIdentitySetV1>(), Has.Count.EqualTo(1), "rebuilt from the stream, the changed identity is the one that stands");
    }

    [Test]
    public void Given_An_Organisation_Then_Its_Account_Rebuilds_From_Its_Stream()
    {
        CreateOrganisation();
        var rebuilt = _repo.GetById<Domain.Aggregates.ManagingAccount>(OrganisationId);
        Assert.That(rebuilt.AggregateId, Is.EqualTo(OrganisationId));
        Assert.That(rebuilt.UncommitedEvents(), Is.Empty);
    }

    private void Stored(string key, long bytes, string upload, DateTime? at = null) =>
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/record-object-stored.json", new Dictionary<string, dynamic?> { ["Key"] = key, ["Bytes"] = bytes, ["Upload"] = upload }, at ?? OnboardedAt.AddHours(3)));
    private void Deleted(string key, string upload = UploadA, DateTime? at = null) =>
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/record-object-deleted.json", new Dictionary<string, dynamic?> { ["Key"] = key, ["Upload"] = upload }, at ?? OnboardedAt.AddHours(4)));

    private const string UploadA = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private const string UploadB = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";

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
    public void An_object_key_past_256_bytes_is_not_recorded()
    {
        Onboard();
        Bare().Process(Helpers.BuildCloudRequest("./PayloadSamples/record-object-stored.json", new Dictionary<string, dynamic?> { ["Key"] = new string('a', 257) }, OnboardedAt.AddHours(3)));
        Stored(new string('b', 256), 1, UploadA);
        Assert.That(Of<ObjectStoredV1>().Select(e => e.Key.Length), Is.EqualTo(new[] { 256 }));
    }
}
