using Adapter;
using Domain.Events;
using Domain.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Tests.Fakes;

namespace Tests;

/// <summary>An invitation's email: the Worker sends what the aggregate says is due, and the aggregate records what came of it.</summary>
public class InvitationEmailTests
{
    private const string Workspace = "7c1e2d3f-4a5b-4c6d-8e9f-0a1b2c3d4e5f";
    private const string Second = "a1b2c3d4-0000-4000-8000-000000000002";
    private static readonly DateTime Created = new(2026, 11, 1, 9, 0, 0, DateTimeKind.Utc);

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
        _now = Created;
        _options = new WorkerOptions { UtcNow = () => _now, Email = _mail, SiteUrl = "https://windlet.test" };
        _sut = new Worker(_repo, _options, NullLogger.Instance, SchemaCatalogue.FromDirectory());
    }

    private void Send(string sample, DateTime at, Dictionary<string, dynamic?>? values = null) =>
        _sut.Process(Helpers.BuildCloudRequest($"./PayloadSamples/{sample}.json", values ?? [], at));

    private void Create() => Send("create-workspace", Created);
    private void Invite(DateTime? at = null, Dictionary<string, dynamic?>? values = null) => Send("invite-member", at ?? Created.AddMinutes(5), values);
    private void Email(DateTime? at = null, Dictionary<string, dynamic?>? values = null) => Send("send-invitation-email", at ?? Created.AddMinutes(6), values);

    private List<T> Of<T>() => _repo.EventStore.TryGetValue(Workspace, out var e) ? e.OfType<T>().ToList() : [];

    [Test]
    public void A_waiting_invitation_is_emailed_once_naming_who_invited_with_the_sites_own_link()
    {
        Create();
        Invite();
        Email();
        Email(Created.AddMinutes(7));

        var mail = _mail.Sent.Single();
        Assert.Multiple(() =>
        {
            Assert.That(mail.To, Is.EqualTo("maria@example.com"));
            Assert.That(mail.Subject, Is.EqualTo("owner@example.com invited you to a workspace on Windlet"), "no free text in the subject");
            Assert.That(mail.Text, Does.Contain("\"Acme Robotics\"").And.Contain("https://windlet.test/accounts").And.Contain("ignore this email"));
            Assert.That(mail.Html, Does.Contain("href=\"https://windlet.test/accounts\"").And.Contain(">Open Windlet</a>"));
            Assert.That(Of<InvitationEmailedV1>().Single().InvitationId, Is.EqualTo("a1b2c3d4-0000-4000-8000-000000000001"), "a redelivery sends nothing more");
        });
    }

    [Test]
    public void What_a_person_wrote_is_escaped_in_the_html_and_stripped_of_bidirectional_controls()
    {
        var mail = InvitationEmails.Compose("maria@example.com", "<script>alert(1)</script>\u202Eevil", "owner@example.com", Created, "https://windlet.test");

        Assert.That(mail.Html, Does.Not.Contain("<script>"));
        Assert.That((mail.Subject + mail.Text + mail.Html).Contains('\u202E'), Is.False, "a char compare: a culture's compare ignores this control");
    }

    [TestCase("microsoft", "Microsoft")]
    [TestCase("google", "Google")]
    public void To_a_workspace_entered_through_its_company_it_names_that_sign_in(string provider, string said)
    {
        var mail = InvitationEmails.Compose("maria@example.com", "Acme", "owner@example.com", Created, "https://windlet.test", provider);
        foreach (var body in new[] { mail.Text, mail.Html })
            Assert.That(body, Does.Contain($"choose Sign in with {said}").And.Contain("maria@example.com").And.Contain("already have a Windlet account"));
    }

    [Test]
    public void A_connected_workspaces_invitation_is_emailed_naming_its_own_directory()
    {
        Create();
        Send("connect-directory", Created.AddMinutes(1));
        Invite();
        Email();
        Assert.That(_mail.Sent.Single().Text, Does.Contain("choose Sign in with Microsoft"));
    }

    [Test]
    public void A_withdrawn_answered_or_expired_invitation_is_not_emailed()
    {
        Create();
        Invite();
        Send("cancel-invitation", Created.AddMinutes(5).AddSeconds(30));
        Email();
        Invite(Created.AddMinutes(8), new() { ["InvitationId"] = Second });
        _now = Created.AddMinutes(8) + Workspaces.InvitationTtl;
        Email(Created.AddMinutes(9), new() { ["InvitationId"] = Second });

        Assert.That(_mail.Sent, Is.Empty, "expired by the handler's clock, though the command was sent while it waited");
    }

    [Test]
    public void An_address_refused_for_good_is_recorded_and_never_tried_again_and_a_transient_failure_is_tried_again()
    {
        Create();
        Invite();
        _mail.Next = EmailDeliveryResult.Transient(503, "busy");
        Email();
        Assert.That(Of<InvitationEmailedV1>().Concat<Evento.Event>(Of<InvitationEmailRejectedV1>()), Is.Empty, "nothing decided, nothing recorded");

        _mail.Next = EmailDeliveryResult.Rejected(400, "to parameter is not a valid address");
        _now = Created.AddMinutes(10);
        Email(Created.AddMinutes(10));
        Email(Created.AddMinutes(11));

        Assert.That(_mail.Sent, Has.Count.EqualTo(2), "tried again after the transient failure, never after the refusal");
        Assert.That(Of<InvitationEmailRejectedV1>().Single().Reason, Is.EqualTo("HTTP 400"), "the status only: the provider's words may quote the address");
    }

    [Test]
    public void After_a_failure_that_decided_nothing_the_provider_is_left_alone_for_a_while_across_messages()
    {
        Create();
        Invite();
        Invite(Created.AddMinutes(5), new() { ["InvitationId"] = Second, ["Email"] = "joan@example.com" });
        _mail.Next = EmailDeliveryResult.Transient(0, "mail provider unreachable");
        Email();
        // The host makes a Worker per message: the pause outlives this one.
        _sut = new Worker(_repo, _options, NullLogger.Instance, SchemaCatalogue.FromDirectory());
        _mail.Next = EmailDeliveryResult.Sent(200);
        Email(Created.AddMinutes(6), new() { ["InvitationId"] = Second });
        Assert.That(_mail.Sent, Has.Count.EqualTo(1), "the second is not tried while the provider is paused: the queue does not wait on it");
        Assert.That(Of<InvitationEmailedV1>(), Is.Empty, "and nothing is recorded, so the alignment sends it again");

        _now = Created + MailPause.Length;
        Email(Created.AddMinutes(16), new() { ["InvitationId"] = Second });
        Assert.That(Of<InvitationEmailedV1>().Single().InvitationId, Is.EqualTo(Second));
    }

    [Test]
    public void With_no_mail_settings_nothing_is_recorded_so_it_is_sent_once_they_exist()
    {
        _options.Email = null;
        Create();
        Invite();
        Email();
        Assert.That(Of<InvitationEmailedV1>(), Is.Empty);

        _options.Email = _mail;
        Email(Created.AddMinutes(7));
        Assert.That(Of<InvitationEmailedV1>(), Has.Count.EqualTo(1));
    }

    [Test]
    public void The_provider_text_is_logged_without_the_recipient_and_bounded()
    {
        var redacted = Host.MailgunEmailDelivery.Redact("bad address Maria@Example.com\n" + new string('x', 400), "maria@example.com");

        Assert.That(redacted, Does.Not.Contain("Maria@Example.com").And.Contain("[recipient]"));
        Assert.That(redacted, Has.Length.LessThanOrEqualTo(301));
        Assert.That(redacted, Does.Not.Contain("\n"));
    }

    [TestCase(null, "Windlet <invitations@mg.windlet.io>")]
    [TestCase(SupportEmails.From, SupportEmails.From)]
    public void A_message_goes_from_its_own_address_when_it_names_one_and_otherwise_from_the_settings(string? own, string sentFrom)
    {
        var wire = new CapturingWire();
        var delivery = new Host.MailgunEmailDelivery(new HttpClient(wire), new Host.MailgunOptions("https://api.eu.mailgun.net", "mg.windlet.io", "Windlet <invitations@mg.windlet.io>", "k"), NullLogger<Host.MailgunEmailDelivery>.Instance);

        var result = delivery.Send(new EmailMessage("someone@example.com", "s", "t", "<p>t</p>", "tag", own));

        Assert.That(result.Outcome, Is.EqualTo(EmailDeliveryOutcome.Sent));
        Assert.That(wire.Form!["from"], Is.EqualTo(sentFrom));
    }

    private sealed class CapturingWire : HttpMessageHandler
    {
        public Dictionary<string, string>? Form { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var sent = await request.Content!.ReadAsStringAsync(cancellationToken);
            Form = sent.Split('&').Select(p => p.Split('=', 2)).ToDictionary(p => Uri.UnescapeDataString(p[0]), p => Uri.UnescapeDataString(p[1].Replace('+', ' ')));
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK);
        }
    }

    [Test]
    public void Mail_settings_are_complete_only_with_all_four_and_one_address_as_the_sender()
    {
        Assert.That(new Host.MailgunOptions("https://api.eu.mailgun.net", "mg.windlet.io", "Windlet <invitations@mg.windlet.io>", "k").IsComplete, Is.True);
        Assert.That(new Host.MailgunOptions("https://api.eu.mailgun.net", "mg.windlet.io", "not an address", "k").IsComplete, Is.False);
        Assert.That(new Host.MailgunOptions("https://api.eu.mailgun.net", "", "Windlet <invitations@mg.windlet.io>", "k").IsComplete, Is.False);
    }
}
