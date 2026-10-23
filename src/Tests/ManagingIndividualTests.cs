using Adapter;
using Domain.Events;
using Microsoft.Extensions.Logging.Abstractions;
using Tests.Fakes;

namespace Tests;

/// <summary>
/// The account through the Worker with the in-memory repository: opened once, its support thread, its key, its close.
/// Assertions read the EVENTS the repository stored and the behaviour a following command shows, never a field.
/// </summary>
public class ManagingIndividualTests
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
        _sut = new Worker(_repo, new WorkerOptions { UtcNow = () => OnboardedAt }, NullLogger.Instance);
    }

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
            Assert.That(evt.Message, Is.EqualTo("Love the AI analysts — could the chart support comparing two symbols?"));
            Assert.That(evt.Page, Is.EqualTo("/tenants/CORR-PORT-001/feeds/NASDAQ:MSFT"));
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
        Onboard();
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/submit-feedback-empty.json"));
        Feedback(new DateTime(2025, 7, 1, 0, 0, 0, DateTimeKind.Utc), new Dictionary<string, dynamic?> { ["Message"] = new string('x', 4001) });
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
            Assert.That(evt.Message, Does.StartWith("Comparing two symbols"));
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
            Assert.That(evt.Message, Does.StartWith("Comparing two symbols"));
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

        // An answer that names no administrator is refused, never recorded as nobody's
        AdminReply(new DateTime(2025, 7, 1, 10, 9, 0, DateTimeKind.Utc),
            new Dictionary<string, dynamic?> { ["ReplyId"] = "aaaaaaaa-0000-4000-8000-00000000f005", ["AuthorId"] = "  " });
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
}
