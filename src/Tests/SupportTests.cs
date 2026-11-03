using Adapter;
using Domain.Events;
using Domain.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Tests.Fakes;

namespace Tests;

/// <summary>The support thread through the Worker: a person's messages, our answers, and each answer's email.</summary>
public class SupportTests
{
    private const string TenantId = "CORR-PORT-001";
    private const string Reply = "aaaaaaaa-0000-4000-8000-00000000f004";
    private static readonly DateTime Start = new(2026, 11, 2, 9, 0, 0, DateTimeKind.Utc);

    private sealed class FakeMail : IEmailDelivery
    {
        public List<EmailMessage> Sent { get; } = [];
        public EmailDeliveryResult Next { get; set; } = EmailDeliveryResult.Sent(200);
        public EmailDeliveryResult Send(EmailMessage message)
        {
            Sent.Add(message);
            return Next;
        }
    }

    private InMemoryDomainRepository _repo = null!;
    private FakeMail _mail = null!;
    private WorkerOptions _options = null!;
    private Worker _sut = null!;
    private DateTime _now;

    [SetUp]
    public void Setup()
    {
        _repo = new InMemoryDomainRepository();
        _mail = new FakeMail();
        _now = Start;
        _options = new WorkerOptions { UtcNow = () => _now, Email = _mail, SiteUrl = "https://windlet.test" };
        _sut = new Worker(_repo, _options, NullLogger.Instance, SchemaCatalogue.FromDirectory());
    }

    private void Send(string sample, DateTime at, Dictionary<string, dynamic?>? values = null) =>
        _sut.Process(Helpers.BuildCloudRequest($"./PayloadSamples/{sample}.json", values ?? [], at));

    private void Onboard(Dictionary<string, dynamic?>? values = null) => Send("onboard-individual", Start, values);
    private void Write(DateTime? at = null, Dictionary<string, dynamic?>? values = null) => Send("submit-feedback-1_0", at ?? Start.AddMinutes(5), values);
    private void Answer(DateTime? at = null, Dictionary<string, dynamic?>? values = null) => Send("submit-support-reply", at ?? Start.AddMinutes(10), values);
    private void Email(DateTime? at = null) => Send("send-support-reply-email", at ?? Start.AddMinutes(11));

    private static string Id(int n) => $"0a1b2c3d-4e5f-4a6b-8c7d-{n:D12}";
    private List<Evento.Event> Events => _repo.EventStore.TryGetValue(TenantId, out var e) ? e : [];
    private List<T> Of<T>() => Events.OfType<T>().ToList();

    [Test]
    public void A_persons_message_is_recorded_with_its_path_context_and_trail_and_no_address_and_its_sender_on_the_metadata()
    {
        Onboard();
        Write();

        var evt = Of<FeedbackSubmittedV2>().Single();
        Assert.Multiple(() =>
        {
            Assert.That(evt.FeedbackId, Is.EqualTo("0a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d"));
            Assert.That(evt.Message, Does.StartWith("Could the usage page"));
            Assert.That(evt.Page, Is.EqualTo("/accounts/CORR-PORT-001/usage"));
            Assert.That(evt.Context["pageTitle"], Is.EqualTo("Usage"));
            Assert.That(evt.Trail, Is.EqualTo(new[] { "10:47:12 open usage", "10:48:01 open job 12" }));
            Assert.That(evt.Metadata["sender-kind"], Is.EqualTo("person"));
            Assert.That(typeof(FeedbackSubmittedV2).GetProperty("Email"), Is.Null, "the mailer reads the address from the account");
        });
    }

    [Test]
    public void The_same_id_is_one_message_whatever_its_stamp_and_a_message_stamped_earlier_with_a_new_id_still_lands()
    {
        Onboard();
        Write(Start.AddMinutes(5));
        Write(Start.AddMinutes(6));
        Write(Start.AddMinutes(7), new() { ["FeedbackId"] = "0A1B2C3D-4E5F-4A6B-8C7D-9E0F1A2B3C4D" });
        Assert.That(Of<FeedbackSubmittedV2>(), Has.Count.EqualTo(1), "the edge stamps each send with its own clock: the id is what repeats");

        Write(Start.AddMinutes(1), new() { ["FeedbackId"] = Id(2) });
        Assert.That(Of<FeedbackSubmittedV2>(), Has.Count.EqualTo(2), "a host a little behind loses nothing");
    }

    [Test]
    public void The_words_are_cleaned_and_keep_their_lines_and_blank_or_overlong_words_record_nothing()
    {
        _sut = new Worker(_repo, _options, NullLogger.Instance);
        Onboard();
        Write(values: new() { ["Message"] = "  first\u0007 line\nsecond ‮  " });
        Assert.That(Of<FeedbackSubmittedV2>().Single().Message, Does.StartWith("first line\nsecond"));

        Write(values: new() { ["FeedbackId"] = Id(2), ["Message"] = "   " });
        Write(values: new() { ["FeedbackId"] = Id(3), ["Message"] = new string('x', 4001) });
        Assert.That(Of<FeedbackSubmittedV2>(), Has.Count.EqualTo(1));
    }

    [Test]
    public void What_cannot_be_used_of_the_moment_is_dropped_never_the_message()
    {
        _sut = new Worker(_repo, _options, NullLogger.Instance);
        var context = new Dictionary<string, string> { ["pageTitle"] = "Usage", ["no spaces"] = "dropped", ["long"] = new string('x', 301), ["blank"] = "  " };
        for (var i = 0; i < 40; i++) context[$"k{i}"] = "v";
        var trail = Enumerable.Range(0, 30).Select(i => $"step {i}").Prepend(new string('x', 161)).ToList();
        Onboard();
        Write(values: new() { ["Page"] = "/accounts/a?token=secret#x", ["Context"] = context, ["Trail"] = trail });
        Write(values: new() { ["FeedbackId"] = Id(2), ["Page"] = "https://elsewhere.example/a", ["Context"] = null, ["Trail"] = null });

        var (first, second) = (Of<FeedbackSubmittedV2>()[0], Of<FeedbackSubmittedV2>()[1]);
        Assert.Multiple(() =>
        {
            Assert.That(first.Page, Is.EqualTo("/accounts/a"), "a path, nothing after it");
            Assert.That(first.Context, Has.Count.EqualTo(SupportMessages.MaxContextEntries));
            Assert.That(first.Context.Keys, Does.Contain("pageTitle").And.Not.Contain("no spaces").And.Not.Contain("long").And.Not.Contain("blank"));
            Assert.That(first.Trail, Has.Count.EqualTo(SupportMessages.MaxTrailEntries));
            Assert.That(first.Trail[0], Is.EqualTo("step 0"));
            Assert.That(second.Page, Is.Empty);
            Assert.That(second.Context, Is.Empty);
            Assert.That(second.Trail, Is.Empty);
        });
    }

    [Test]
    public void An_answer_goes_from_the_support_address()
    {
        Assert.That(SupportEmails.Compose("someone@example.com", "Looking now", "https://windlet.test").From, Is.EqualTo("Windlet <support@windlet.io>"));
    }

    [Test]
    public void Past_the_limits_its_schema_states_a_message_is_refused_naming_the_field()
    {
        Onboard();
        var refused = Assert.Throws<ArgumentException>(() => Write(values: new() { ["Trail"] = Enumerable.Repeat("step", 21).ToList() }));
        Assert.That(refused!.Message, Does.Contain("Trail"));
        Assert.That(Of<FeedbackSubmittedV2>(), Is.Empty);
    }

    [Test]
    public void Past_twenty_unanswered_nothing_is_recorded_and_an_answer_opens_the_thread_again()
    {
        Onboard();
        for (var i = 0; i < SupportMessages.MaxUnanswered + 3; i++) Write(values: new() { ["FeedbackId"] = Id(i) });
        Assert.That(Of<FeedbackSubmittedV2>(), Has.Count.EqualTo(SupportMessages.MaxUnanswered));

        Answer();
        Write(values: new() { ["FeedbackId"] = Id(100) });
        Assert.That(Of<FeedbackSubmittedV2>(), Has.Count.EqualTo(SupportMessages.MaxUnanswered + 1));
    }

    [Test]
    public void An_answer_lands_once_per_id_and_who_answered_is_its_sender_never_a_field()
    {
        Onboard();
        Write();
        Answer();
        Answer(Start.AddMinutes(20));

        var evt = Of<SupportReplyPostedV3>().Single();
        Assert.Multiple(() =>
        {
            Assert.That(evt.ReplyId, Is.EqualTo(Reply));
            Assert.That(evt.Message, Does.StartWith("Seconds per job"));
            Assert.That(evt.Metadata["sender-id"], Is.EqualTo("9a1b2c3d-0000-4000-8000-00000000ad01"));
            Assert.That(evt.Metadata["sender-kind"], Is.EqualTo("admin"));
            Assert.That(evt.Metadata["$correlationId"], Is.EqualTo(TenantId), "the stream is the person's, never the administrator's");
            Assert.That(typeof(SupportReplyPostedV3).GetProperties().Select(p => p.Name), Does.Not.Contain("AuthorId").And.Not.Contain("AuthorEmail").And.Not.Contain("Email"));
        });
    }

    [Test]
    public void An_answer_that_names_no_sender_is_nobodys_and_is_not_recorded()
    {
        Onboard();
        var request = Helpers.BuildCloudRequest("./PayloadSamples/submit-support-reply.json", [], Start.AddMinutes(10));
        var data = System.Text.Json.Nodes.JsonNode.Parse(request.Data.ToString()!)!.AsObject();
        data.Remove(Sender.IdField);
        data.Remove(Sender.KindField);
        request.Data = data.ToJsonString();
        _sut.Process(request);
        Assert.That(Of<SupportReplyPostedV3>(), Is.Empty);
    }

    [Test]
    public void An_account_never_onboarded_is_an_entry_on_the_dead_letter_queue_for_both_directions_since_someone_waits_on_it()
    {
        Assert.Throws<Evento.AggregateNotFoundException>(() => Write());
        Assert.Throws<Evento.AggregateNotFoundException>(() => Answer());
        Assert.That(_repo.EventStore, Is.Empty);
    }

    [Test]
    public void A_workspaces_account_has_no_thread()
    {
        const string workspace = "7c1e2d3f-4a5b-4c6d-8e9f-0a1b2c3d4e5f";
        Send("create-workspace", Start);
        Write(values: new() { ["TenantId"] = workspace, ["SenderId"] = workspace });
        Answer(values: new() { ["TenantId"] = workspace });
        Assert.That(_repo.EventStore[workspace].OfType<FeedbackSubmittedV2>().Concat<Evento.Event>(_repo.EventStore[workspace].OfType<SupportReplyPostedV3>()), Is.Empty);
    }

    [Test]
    public void A_message_replayed_from_before_this_version_still_counts_on_the_thread()
    {
        Onboard();
        var metadata = new Dictionary<string, string> { ["$correlationId"] = TenantId };
        _repo.EventStore[TenantId].Add(new FeedbackSubmittedV1(Id(1), "older", "/", "ada@example.com", metadata));
        _repo.EventStore[TenantId].Add(new SupportReplyPostedV2(Reply, "older answer", "someone", "a@example.com", "ada@example.com", metadata));

        Write(values: new() { ["FeedbackId"] = Id(1) });
        Answer();
        Email();

        Assert.Multiple(() =>
        {
            Assert.That(Of<FeedbackSubmittedV2>(), Is.Empty, "the id is held from V1");
            Assert.That(Of<SupportReplyPostedV3>(), Is.Empty, "the id is held from V2");
            Assert.That(_mail.Sent, Is.Empty, "an answer of V2 was never to be emailed");
        });
    }

    [Test]
    public void An_answer_is_emailed_once_to_the_accounts_address_with_the_words_kept_and_the_sites_own_link()
    {
        Onboard();
        Write();
        Answer(values: new() { ["Message"] = "Line one.\n<b>Line</b> two." });
        Email();
        Email(Start.AddMinutes(12));

        var mail = _mail.Sent.Single();
        Assert.Multiple(() =>
        {
            Assert.That(mail.To, Is.EqualTo("ada@example.com"));
            Assert.That(mail.Subject, Is.EqualTo("We answered your message on Windlet"), "no text anyone typed in the subject");
            Assert.That(mail.Tag, Is.EqualTo("support-reply"));
            Assert.That(mail.Text, Does.Contain("Line one.\n<b>Line</b> two.").And.Contain("speech bubble").And.Contain("https://windlet.test/accounts"));
            Assert.That(mail.Html, Does.Contain("Line one.<br>&lt;b&gt;Line&lt;/b&gt; two.").And.Contain("href=\"https://windlet.test/accounts\""));
            Assert.That(Of<SupportReplyEmailedV1>().Single().ReplyId, Is.EqualTo(Reply), "a redelivery sends nothing more");
        });
    }

    [Test]
    public void A_transient_failure_records_nothing_and_is_tried_again_and_the_answer_stands()
    {
        Onboard();
        Answer();
        _mail.Next = EmailDeliveryResult.Transient(503, "busy");
        Email();
        Assert.That(Of<SupportReplyEmailedV1>().Concat<Evento.Event>(Of<SupportReplyEmailRejectedV1>()), Is.Empty);
        Assert.That(_options.MailPause.Until, Is.EqualTo(_now + MailPause.Length), "the provider is left alone for a while, as for an invitation");

        _now = Start + MailPause.Length;
        _mail.Next = EmailDeliveryResult.Sent(200);
        Email();
        Assert.Multiple(() =>
        {
            Assert.That(_mail.Sent, Has.Count.EqualTo(2));
            Assert.That(Of<SupportReplyEmailedV1>(), Has.Count.EqualTo(1));
            Assert.That(Of<SupportReplyPostedV3>(), Has.Count.EqualTo(1));
        });
    }

    [Test]
    public void An_address_refused_for_good_is_one_fact_naming_the_status_only_and_never_tried_again()
    {
        Onboard();
        Answer();
        _mail.Next = EmailDeliveryResult.Rejected(400, "ada@example.com is not a valid address");
        Email();
        Email(Start.AddMinutes(12));

        Assert.Multiple(() =>
        {
            Assert.That(_mail.Sent, Has.Count.EqualTo(1));
            Assert.That(Of<SupportReplyEmailRejectedV1>().Single().Reason, Is.EqualTo("HTTP 400"));
            Assert.That(Of<SupportReplyPostedV3>(), Has.Count.EqualTo(1), "the answer stands");
        });
    }

    [Test]
    public void An_account_with_no_address_settles_the_email_as_refused_since_it_can_never_go()
    {
        Onboard(new() { ["Email"] = null });
        Answer();
        Email();

        Assert.Multiple(() =>
        {
            Assert.That(_mail.Sent, Is.Empty);
            Assert.That(Of<SupportReplyEmailRejectedV1>().Single().Reason, Is.EqualTo("no address"));
        });
    }

    [Test]
    public void With_no_mail_settings_nothing_is_recorded_so_it_is_sent_once_they_exist()
    {
        _options.Email = null;
        Onboard();
        Answer();
        Email();
        Assert.That(Of<SupportReplyEmailedV1>().Concat<Evento.Event>(Of<SupportReplyEmailRejectedV1>()), Is.Empty);

        _options.Email = _mail;
        Email(Start.AddMinutes(12));
        Assert.That(Of<SupportReplyEmailedV1>(), Has.Count.EqualTo(1));
    }

    [Test]
    public void An_account_closed_takes_no_more_emails_nor_an_unknown_answer_nor_an_unknown_account()
    {
        Onboard();
        Answer();
        Send("close-account", Start.AddMinutes(11));
        Email(Start.AddMinutes(12));
        Assert.That(_mail.Sent, Is.Empty);

        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/send-support-reply-email.json", new Dictionary<string, dynamic?> { ["TenantId"] = "nobody" }, Start));
        Assert.That(_mail.Sent, Is.Empty);
        Assert.That(_repo.EventStore.ContainsKey("nobody"), Is.False);
    }
}
