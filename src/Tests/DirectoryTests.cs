using Adapter;
using Domain.Events;
using Microsoft.Extensions.Logging.Abstractions;
using Tests.Fakes;

namespace Tests;

/// <summary>A workspace entered through its company's directory (Windlet.Ui#41), through the Worker: who may connect it, whom it lets in.</summary>
public class DirectoryTests
{
    private const string Workspace = "7c1e2d3f-4a5b-4c6d-8e9f-0a1b2c3d4e5f";
    private const string Owner = "6f2a1c4e-1111-4bbb-9ccc-000000000001";
    private const string Maria = "6f2a1c4e-2222-4bbb-9ccc-000000000002";
    private const string Tenant = "11111111-2222-4333-8444-555555555555";
    private static readonly DateTime Created = new(2026, 11, 1, 9, 0, 0, DateTimeKind.Utc);

    private Worker _sut = null!;
    private InMemoryDomainRepository _repo = null!;

    [SetUp]
    public void Setup()
    {
        _repo = new InMemoryDomainRepository();
        _sut = new Worker(_repo, new WorkerOptions { UtcNow = () => Created, MintUserCode = () => "CDFGHJKM" }, NullLogger.Instance, SchemaCatalogue.FromDirectory());
        Send("create-workspace", Created);
    }

    private void Send(string sample, DateTime at, Dictionary<string, dynamic?>? values = null) =>
        _sut.Process(Helpers.BuildCloudRequest($"./PayloadSamples/{sample}.json", values ?? [], at));

    private List<T> Of<T>() => _repo.EventStore[Workspace].OfType<T>().ToList();
    private static DateTime Hour(int hours) => Created.AddHours(hours);

    [Test]
    public void The_owner_connects_their_directory_and_is_who_they_are_in_it()
    {
        Send("connect-directory", Hour(1));
        Assert.Multiple(() =>
        {
            Assert.That(Of<DirectoryConnectedV1>().Select(e => (e.Provider, e.Directory, e.ConnectedBy, e.ConnectedAt)), Is.EqualTo(new[] { ("microsoft", Tenant, Owner, Hour(1)) }));
            Assert.That(Of<MemberIdentityLinkedV1>().Select(e => (e.MemberId, e.Directory, e.Subject)), Is.EqualTo(new[] { (Owner, Tenant, "owner-oid") }));
        });
    }

    [Test]
    public void Nobody_else_connects_one_and_a_second_waits_for_the_first_to_be_disconnected()
    {
        Send("connect-directory", Hour(1), new() { ["ConnectedBy"] = Maria });
        Assert.That(Of<DirectoryConnectedV1>(), Is.Empty);

        Send("connect-directory", Hour(2));
        Send("connect-directory", Hour(3), new() { ["Provider"] = "google", ["Directory"] = "example.com" });
        Assert.That(Of<DirectoryConnectedV1>(), Has.Count.EqualTo(1));

        Send("disconnect-directory", Hour(4));
        Send("connect-directory", Hour(2));
        Assert.That(Of<DirectoryConnectedV1>(), Has.Count.EqualTo(1), "a redelivery connects nothing back");
        Send("connect-directory", Hour(5), new() { ["Provider"] = "google", ["Directory"] = "example.com" });
        Assert.That(Of<DirectoryConnectedV1>().Last().Directory, Is.EqualTo("example.com"));
    }

    [Test]
    public void Someone_of_the_directory_is_a_member_on_their_first_sign_in_and_is_told_once()
    {
        Send("connect-directory", Hour(1));
        Send("admit-member", Hour(2));
        Send("admit-member", Hour(3));
        Assert.Multiple(() =>
        {
            Assert.That(Of<MemberAdmittedV1>().Select(e => (e.MemberId, e.Email, e.Role, e.AdmittedAt)), Is.EqualTo(new[] { (Maria, "maria@example.com", "member", Hour(2)) }));
            Assert.That(Of<MemberIdentityLinkedV1>().Select(e => e.MemberId), Is.EqualTo(new[] { Owner, Maria }));
        });
    }

    [Test]
    public void Another_directory_lets_nobody_in_nor_does_none()
    {
        Send("admit-member", Hour(1));
        Send("connect-directory", Hour(2));
        Send("admit-member", Hour(3), new() { ["Directory"] = "99999999-2222-4333-8444-555555555555" });
        Send("admit-member", Hour(3), new() { ["Provider"] = "google" });
        Assert.That(Of<MemberAdmittedV1>(), Is.Empty);
    }

    [Test]
    public void Someone_the_owner_removed_comes_back_by_an_invitation_alone()
    {
        Send("connect-directory", Hour(1));
        Send("admit-member", Hour(2));
        Send("remove-member", Hour(3));
        Send("admit-member", Hour(4));
        Assert.That(Of<MemberAdmittedV1>(), Has.Count.EqualTo(1));

        Send("invite-member", Hour(5), new() { ["Email"] = "someone@example.com" });
        Send("admit-member", Hour(6));
        Assert.That(Of<MemberAdmittedV1>(), Has.Count.EqualTo(1), "someone else's invitation is not theirs");

        Send("invite-member", Hour(7), new() { ["InvitationId"] = "a1b2c3d4-0000-4000-8000-0000000000aa" });
        Send("admit-member", Hour(8));
        Assert.That(Of<MemberJoinedV1>(), Has.Count.EqualTo(1), "invited back at the address they had: their next sign-in lets them in");
    }

    [Test]
    public void One_that_takes_in_only_the_invited_lets_nobody_new_in_on_an_invitation_withdrawn_meanwhile()
    {
        Dictionary<string, dynamic?> only = new() { ["InvitedOnly"] = true };
        Send("connect-directory", Hour(1));
        Send("invite-member", Hour(2));
        Send("cancel-invitation", Hour(3));
        Send("admit-member", Hour(4), only);
        Assert.That(Of<MemberIdentityLinkedV1>(), Has.Count.EqualTo(1), "the owner's alone");

        Send("invite-member", Hour(5), new() { ["InvitationId"] = "a1b2c3d4-0000-4000-8000-0000000000aa" });
        Send("admit-member", Hour(6), only);
        Assert.That((Of<MemberJoinedV1>().Count, Of<MemberAdmittedV1>().Count), Is.EqualTo((1, 0)));
    }

    [Test]
    public void A_sign_in_takes_up_the_invitation_waiting_for_that_address_and_leaves_the_others()
    {
        const string hers = "a1b2c3d4-0000-4000-8000-0000000000aa", other = "a1b2c3d4-0000-4000-8000-0000000000bb", again = "a1b2c3d4-0000-4000-8000-0000000000cc";
        Send("connect-directory", Hour(1));
        Send("invite-member", Hour(2), new() { ["InvitationId"] = other, ["Email"] = "someone@example.com" });
        Send("invite-member", Hour(2), new() { ["InvitationId"] = hers });
        Send("admit-member", Hour(3));
        Assert.Multiple(() =>
        {
            Assert.That(Of<MemberJoinedV1>().Select(e => (e.InvitationId, e.MemberId, e.Email)), Is.EqualTo(new[] { (hers, Maria, "maria@example.com") }));
            Assert.That(Of<MemberAdmittedV1>(), Is.Empty);
            Assert.That(Of<MemberIdentityLinkedV1>().Last().MemberId, Is.EqualTo(Maria));
        });

        Send("remove-member", Hour(4));
        Send("invite-member", Hour(5), new() { ["InvitationId"] = again });
        Send("admit-member", Hour(6));
        Assert.That(Of<MemberJoinedV1>().Last().InvitationId, Is.EqualTo(again), "the first one is spent, so nothing stands in the way of inviting them again");
    }

    [Test]
    public void An_invitation_withdrawn_lapsed_or_older_than_the_removal_lets_nobody_back()
    {
        const string invitation = "a1b2c3d4-0000-4000-8000-0000000000aa";
        Send("connect-directory", Hour(1));
        Send("admit-member", Hour(2));
        Send("remove-member", Hour(3));
        Send("invite-member", Hour(4), new() { ["InvitationId"] = invitation });
        Send("cancel-invitation", Hour(5), new() { ["InvitationId"] = invitation });
        Send("admit-member", Hour(6));
        Assert.That(Of<MemberAdmittedV1>(), Has.Count.EqualTo(1), "withdrawn");

        Send("invite-member", Hour(7), new() { ["InvitationId"] = "a1b2c3d4-0000-4000-8000-0000000000bb" });
        Send("admit-member", Created.AddDays(30));
        Assert.That(Of<MemberAdmittedV1>(), Has.Count.EqualTo(1), "lapsed");

        Send("admit-member", Hour(8));
        Send("remove-member", Hour(9));
        Send("admit-member", Hour(10));
        Assert.That(Of<MemberAdmittedV1>().Count + Of<MemberJoinedV1>().Count, Is.EqualTo(2), "removed again: the invitation that brought them back once is spent");
    }

    [Test]
    public void An_invitation_the_directory_made_needless_does_not_undo_a_later_removal()
    {
        Send("connect-directory", Hour(1));
        Send("invite-member", Hour(2));
        Send("admit-member", Hour(3));
        Send("remove-member", Hour(4));
        Send("accept-invitation", Hour(5));
        Assert.That(Of<MemberJoinedV1>(), Has.Count.EqualTo(1), "their sign-in took it up, once");

        Send("invite-member", Hour(7), new() { ["InvitationId"] = "a1b2c3d4-0000-4000-8000-0000000000aa" });
        Send("accept-invitation", Hour(8), new() { ["InvitationId"] = "a1b2c3d4-0000-4000-8000-0000000000aa" });
        Assert.That(Of<MemberJoinedV1>(), Has.Count.EqualTo(2), "invited since");
    }

    [Test]
    public void A_person_may_sign_in_as_two_of_the_directorys_accounts_and_each_stays_theirs()
    {
        Send("connect-directory", Hour(1));
        Send("admit-member", Hour(2));
        Send("admit-member", Hour(3), new() { ["Subject"] = "maria-second" });
        Send("admit-member", Hour(4));
        Assert.That(Of<MemberIdentityLinkedV1>().Select(e => e.Subject).Skip(1), Is.EqualTo(new[] { "maria-oid", "maria-second" }), "nothing dropped, nothing told twice");
    }

    [Test]
    public void A_member_from_before_is_linked_and_nobody_signs_in_as_another_member()
    {
        Send("invite-member", Hour(1));
        Send("accept-invitation", Hour(2));
        Send("connect-directory", Hour(3));
        Send("admit-member", Hour(4));
        Assert.That((Of<MemberAdmittedV1>().Count, Of<MemberIdentityLinkedV1>().Last().MemberId), Is.EqualTo((0, Maria)));

        Send("admit-member", Hour(5), new() { ["Subject"] = "owner-oid" });
        Assert.That(Of<MemberIdentityLinkedV1>(), Has.Count.EqualTo(2), "the owner's identity stays the owner's");
    }

    [Test]
    public void The_owner_or_an_administrator_disconnects_it_and_nobody_else()
    {
        Send("connect-directory", Hour(1));
        Send("disconnect-directory", Hour(2), new() { ["DisconnectedBy"] = Maria });
        Assert.That(Of<DirectoryDisconnectedV1>(), Is.Empty);

        Send("disconnect-directory", Hour(3), new() { ["DisconnectedBy"] = "admin-1", ["SenderId"] = "admin-1", ["SenderKind"] = "admin" });
        Assert.That(Of<DirectoryDisconnectedV1>().Select(e => (e.DisconnectedBy, e.Directory)), Is.EqualTo(new[] { ("admin-1", Tenant) }));

        Send("admit-member", Hour(4));
        Assert.That(Of<MemberAdmittedV1>(), Is.Empty, "no directory lets nobody in");

        Send("connect-directory", Hour(5));
        Send("disconnect-directory", Hour(6));
        Assert.That(Of<DirectoryDisconnectedV1>(), Has.Count.EqualTo(2));
    }
}
