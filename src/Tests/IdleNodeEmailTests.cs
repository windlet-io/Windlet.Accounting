using Adapter;
using Domain.Events;
using Domain.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Tests.Fakes;

namespace Tests;

/// <summary>
/// An idle node's email (Windlet.Ui#204): the Worker sends what the aggregate that knows the people says is due, and that aggregate
/// records what came of it, once for a stretch and a person.
/// </summary>
public class IdleNodeEmailTests
{
    private const string Workspace = "7c1e2d3f-4a5b-4c6d-8e9f-0a1b2c3d4e5f";
    private const string Owner = "6f2a1c4e-1111-4bbb-9ccc-000000000001";
    private const string Maria = "6f2a1c4e-2222-4bbb-9ccc-000000000002";
    private const string Person = "CORR-PORT-001";
    private static readonly DateTime Created = new(2026, 11, 1, 9, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Since = new(2026, 11, 1, 11, 30, 0, DateTimeKind.Utc);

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
    private Worker _sut = null!;
    private DateTime _now;

    [SetUp]
    public void Setup()
    {
        _repo = new InMemoryDomainRepository();
        _mail = new FakeMail();
        _now = Created.AddHours(3);
        _sut = new Worker(_repo, new WorkerOptions { UtcNow = () => _now, Email = _mail, SiteUrl = "https://windlet.test" }, NullLogger.Instance, SchemaCatalogue.FromDirectory());
    }

    private void Send(string sample, DateTime at, Dictionary<string, dynamic?>? values = null) =>
        _sut.Process(Helpers.BuildCloudRequest($"./PayloadSamples/{sample}.json", values ?? [], at));

    private void Idle(string tenant = Workspace, DateTime? since = null, string node = "lab-a", DateTime? at = null) =>
        Send("send-idle-node-email", at ?? Created.AddHours(3), new() { ["TenantId"] = tenant, ["Node"] = node, ["Since"] = (since ?? Since).ToString("O") });

    private void WorkspaceWithAnAdminAndAMember()
    {
        Send("create-workspace", Created);
        Send("invite-member", Created.AddMinutes(5));
        Send("accept-invitation", Created.AddMinutes(6));
        Send("set-member-role", Created.AddMinutes(7));
        const string third = "6f2a1c4e-3333-4bbb-9ccc-000000000003", second = "a1b2c3d4-0000-4000-8000-000000000002";
        Send("invite-member", Created.AddMinutes(8), new() { ["InvitationId"] = second, ["Email"] = "joan@example.com" });
        Send("accept-invitation", Created.AddMinutes(9), new() { ["InvitationId"] = second, ["TenantId"] = third, ["MemberId"] = third, ["MemberEmail"] = "joan@example.com" });
    }

    private List<T> Of<T>(string stream = Workspace) => _repo.EventStore.TryGetValue(stream, out var e) ? e.OfType<T>().ToList() : [];

    [Test]
    public void A_workspaces_owner_and_admins_are_each_emailed_once_for_a_stretch_and_a_member_is_not()
    {
        WorkspaceWithAnAdminAndAMember();
        Idle();
        Idle(at: Created.AddHours(4));

        Assert.That(_mail.Sent.Select(m => m.To), Is.EquivalentTo(new[] { "owner@example.com", "maria@example.com" }), "those who bring its machines on and take them off, each at the address they joined with");
        var mail = _mail.Sent.First();
        Assert.That((mail.Subject, mail.Tag, mail.From), Is.EqualTo((IdleNodeEmails.Subject, "idle-node", "Windlet <support@windlet.io>")));
        Assert.That(mail.Text, Does.Contain("The node lab-a in the workspace Acme Robotics has been open with nothing to run since 1 November 2026, 11:30 UTC"));
        Assert.That(mail.Text, Does.Contain("its provider charges for it until the machine is deleted").And.Contain("ask your agent").And.Contain("https://windlet.test/accounts"));
        Assert.That(mail.Html, Does.Contain("<strong>lab-a</strong>").And.Contain("Acme Robotics"));
        var told = Of<IdleNodeEmailedV1>();
        Assert.That(told.Select(e => (e.Node, e.Since, e.MemberId, e.StillOwed)), Is.EqualTo(new[] { ("lab-a", Since, Owner, 1), ("lab-a", Since, Maria, 0) }), "one fact a person, naming who by their id, never their address, and how many still wait");
        Assert.That(told.All(e => e.Metadata["$correlationId"] == Workspace), Is.True);
    }

    [Test]
    public void A_later_stretch_and_another_node_are_each_told_again()
    {
        Send("create-workspace", Created);
        Idle();
        Idle(since: Since.AddHours(1), at: Created.AddHours(5));
        Idle(node: "lab-b");
        Idle(since: Since.AddMilliseconds(400));

        Assert.That(_mail.Sent, Has.Count.EqualTo(3), "a stretch is its node and when it began, to the second");
        Assert.That(Of<IdleNodeEmailedV1>().Select(e => (e.Node, e.Since)), Is.EqualTo(new[] { ("lab-a", Since), ("lab-a", Since.AddHours(1)), ("lab-b", Since) }));
    }

    [Test]
    public void An_address_the_provider_refuses_is_recorded_and_not_tried_again_and_one_it_did_not_decide_is()
    {
        Send("create-workspace", Created);
        _mail.Next = EmailDeliveryResult.Transient(503, "busy");
        Idle();
        Assert.That((_mail.Sent.Count, Of<IdleNodeEmailedV1>().Count, Of<IdleNodeEmailRejectedV1>().Count), Is.EqualTo((1, 0, 0)), "nothing decided, nothing recorded");

        _now = _now.AddHours(1);
        _mail.Next = EmailDeliveryResult.Rejected(400, "to parameter is not a valid address");
        Idle(at: Created.AddHours(4));
        var refused = Of<IdleNodeEmailRejectedV1>().Single();
        Assert.That((refused.Node, refused.Since, refused.MemberId, refused.StillOwed, refused.Reason), Is.EqualTo(("lab-a", Since, Owner, 0, "HTTP 400")), "the provider's status only, never its text");

        _mail.Next = EmailDeliveryResult.Sent(200);
        Idle(at: Created.AddHours(5));
        Assert.That((_mail.Sent.Count, Of<IdleNodeEmailedV1>().Count), Is.EqualTo((2, 0)), "refused for good: not sent again for that stretch");
    }

    private sealed class FailingAfterTheFirst : IEmailDelivery
    {
        public List<EmailMessage> Sent { get; } = [];
        public bool Failing { get; set; } = true;
        public EmailDeliveryResult Send(EmailMessage message)
        {
            Sent.Add(message);
            return Failing && Sent.Count > 1 ? EmailDeliveryResult.Transient(503, "busy") : EmailDeliveryResult.Sent(200);
        }
    }

    [Test]
    public void One_person_emailed_and_another_not_yet_says_one_still_waits_and_the_next_ask_emails_only_them()
    {
        var mail = new FailingAfterTheFirst();
        _sut = new Worker(_repo, new WorkerOptions { UtcNow = () => _now, Email = mail, SiteUrl = "https://windlet.test" }, NullLogger.Instance, SchemaCatalogue.FromDirectory());
        WorkspaceWithAnAdminAndAMember();
        Idle();
        Assert.That(Of<IdleNodeEmailedV1>().Select(e => (e.MemberId, e.StillOwed)), Is.EqualTo(new[] { (Owner, 1) }), "the provider decided nothing for the admin: the record says one still waits, so the stretch is asked again");

        _now = _now.AddMinutes(10);
        mail.Failing = false;
        Idle(at: Created.AddHours(3).AddMinutes(10));
        Assert.That(mail.Sent.Select(m => m.To), Is.EqualTo(new[] { "owner@example.com", "maria@example.com", "maria@example.com" }), "asked again: the owner is not emailed twice");
        Assert.That(Of<IdleNodeEmailedV1>().Select(e => (e.MemberId, e.StillOwed)), Is.EqualTo(new[] { (Owner, 1), (Maria, 0) }));
    }

    [Test]
    public void A_persons_own_account_is_emailed_at_its_own_address_once()
    {
        Send("onboard-individual", Created);
        Idle(Person);
        Idle(Person, at: Created.AddHours(4));

        var mail = _mail.Sent.Single();
        Assert.That(mail.To, Is.EqualTo("ada@example.com"));
        Assert.That(mail.Text, Does.Contain("The node lab-a in your account has been open with nothing to run since"));
        var told = Of<IdleNodeEmailedV1>(Person).Single();
        Assert.That((told.Node, told.Since, told.MemberId, told.StillOwed), Is.EqualTo(("lab-a", Since, Person, 0)));
    }

    [Test]
    public void Nothing_is_sent_for_an_account_nobody_knows_a_workspace_closed_or_a_stretch_that_has_not_begun()
    {
        Idle("0b7f3c1e-5d2a-4e8f-9a6b-1c2d3e4f5a6b");
        Send("create-workspace", Created);
        Idle(since: Created.AddHours(9));
        Send("close-workspace", Created.AddHours(1));
        Idle();

        Assert.That(_mail.Sent, Is.Empty);
        Assert.That((Of<IdleNodeEmailedV1>().Count, Of<IdleNodeEmailRejectedV1>().Count), Is.EqualTo((0, 0)));
    }

    [Test]
    public void The_schema_refuses_a_command_with_no_since_or_a_name_no_node_has()
    {
        Send("create-workspace", Created);
        Assert.Multiple(() =>
        {
            Assert.That(() => Send("send-idle-node-email", Created.AddHours(3), new() { ["Since"] = null }), Throws.ArgumentException.With.Message.Contains("Since"));
            Assert.That(() => Idle(node: "Lab A"), Throws.ArgumentException.With.Message.Contains("Node"));
        });
        Assert.That(_mail.Sent, Is.Empty, "a message the schema refuses reaches no aggregate");
    }
}
