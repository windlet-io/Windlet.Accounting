using Adapter;
using Domain.Events;
using Domain.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Tests.Fakes;

namespace Tests;

/// <summary>
/// A workspace (behavioralstate/spec#200) through the Worker with the in-memory repository: the people on Collaborating, the
/// account on ManagingAccount, both under the workspace's id. Every assertion is on the recorded EVENTS.
/// </summary>
public class WorkspaceTests
{
    private const string Workspace = "7c1e2d3f-4a5b-4c6d-8e9f-0a1b2c3d4e5f";
    private const string Owner = "6f2a1c4e-1111-4bbb-9ccc-000000000001";
    private const string Maria = "6f2a1c4e-2222-4bbb-9ccc-000000000002";
    private static readonly DateTime Created = new(2026, 11, 1, 9, 0, 0, DateTimeKind.Utc);

    private Worker _sut = null!;
    private InMemoryDomainRepository _repo = null!;

    [SetUp]
    public void Setup()
    {
        _repo = new InMemoryDomainRepository();
        _sut = new Worker(_repo, new WorkerOptions { UtcNow = () => Created, MintUserCode = () => "CDFGHJKM" }, NullLogger.Instance, SchemaCatalogue.FromDirectory());
    }

    /// <summary>A worker that validates nothing: for the aggregates' own guards, behind the schema's.</summary>
    private Worker Bare() => new(_repo, new WorkerOptions { UtcNow = () => Created, MintUserCode = () => "CDFGHJKM" }, NullLogger.Instance);

    private void Send(string sample, DateTime at, Dictionary<string, dynamic?>? values = null) =>
        _sut.Process(Helpers.BuildCloudRequest($"./PayloadSamples/{sample}.json", values ?? [], at));

    private void Create(Dictionary<string, dynamic?>? values = null, DateTime? at = null) => Send("create-workspace", at ?? Created, values);
    private void Invite(DateTime? at = null, Dictionary<string, dynamic?>? values = null) => Send("invite-member", at ?? Created.AddMinutes(5), values);
    private void Accept(DateTime? at = null, Dictionary<string, dynamic?>? values = null) => Send("accept-invitation", at ?? Created.AddHours(1), values);

    private List<Evento.Event> Events => _repo.EventStore.TryGetValue(Workspace, out var e) ? e : [];
    private List<T> Of<T>() => Events.OfType<T>().ToList();

    // ── A member's role (spec#292, Remundo's roles) ──

    private static Dictionary<string, dynamic?> Role(string role) => new() { ["RoleId"] = role };

    [Test]
    public void The_owner_makes_a_member_an_admin_and_takes_it_back()
    {
        var first = Created.AddHours(2);
        Create();
        Invite();
        Accept();

        Send("set-member-role", first);
        Send("set-member-role", first.AddHours(1), Role("member"));

        var set = Of<MemberRoleSetV1>();
        Assert.Multiple(() =>
        {
            Assert.That(set.Select(s => (s.MemberId, s.RoleId, s.PreviousRoleId, s.SetBy, s.SetAt)), Is.EqualTo(new[]
            {
                (Maria, "admin", "member", Owner, first),
                (Maria, "member", "admin", Owner, first.AddHours(1))
            }));
            Assert.That(set[0].Metadata["$correlationId"], Is.EqualTo(Workspace));
        });
    }

    [Test]
    public void A_role_redelivered_after_a_later_change_brings_nothing_back()
    {
        var first = Created.AddHours(2);
        Create();
        Invite();
        Accept();
        Send("set-member-role", first);
        Send("set-member-role", first.AddHours(1), Role("member"));

        Send("set-member-role", first);

        Assert.That(Of<MemberRoleSetV1>(), Has.Count.EqualTo(2));
    }

    [Test]
    public void The_role_they_hold_records_nothing()
    {
        Create();
        Invite();
        Accept();

        Send("set-member-role", Created.AddHours(2), Role("member"));

        Assert.That(Of<MemberRoleSetV1>(), Is.Empty);
    }

    [Test]
    public void Only_the_owner_sets_a_role_and_never_their_own_nor_someone_not_in_it()
    {
        var at = Created.AddHours(2);
        Create();
        Invite();

        Send("set-member-role", at);
        Assert.That(Of<MemberRoleSetV1>(), Is.Empty, "invited is not in it yet");

        Accept();
        Send("set-member-role", at, new Dictionary<string, dynamic?> { ["SetBy"] = Maria });
        Send("set-member-role", at, new Dictionary<string, dynamic?> { ["MemberId"] = Owner });

        Assert.That(Of<MemberRoleSetV1>(), Is.Empty);
    }

    [Test]
    public void The_owner_role_is_given_only_by_handing_over()
    {
        Create();
        Invite();
        Accept();

        var worker = Bare();
        worker.Process(Helpers.BuildCloudRequest("./PayloadSamples/set-member-role.json", Role("owner"), Created.AddHours(2)));

        Assert.That(Of<MemberRoleSetV1>(), Is.Empty);
    }

    [Test]
    public void A_handover_ends_the_admin_role_of_the_new_owner_and_a_later_member_role_starts_from_member()
    {
        var handed = Created.AddHours(3);
        Create();
        Invite();
        Accept();
        Send("set-member-role", Created.AddHours(2));
        Send("hand-over-workspace", handed);

        Send("set-member-role", handed.AddHours(1), new Dictionary<string, dynamic?> { ["MemberId"] = Owner, ["SetBy"] = Maria });

        Assert.That(Of<MemberRoleSetV1>().Last().PreviousRoleId, Is.EqualTo("member"), "the former owner is a member from the handover");
    }

    [Test]
    public void Someone_who_left_and_came_back_is_a_member_again()
    {
        const string second = "a1b2c3d4-0000-4000-8000-000000000002";
        var removal = Created.AddHours(3);
        Create();
        Invite();
        Accept();
        Send("set-member-role", Created.AddHours(2));
        Send("remove-member", removal);
        Invite(removal.AddHours(1), new Dictionary<string, dynamic?> { ["InvitationId"] = second });
        Accept(removal.AddHours(2), new Dictionary<string, dynamic?> { ["InvitationId"] = second });

        Send("set-member-role", removal.AddHours(3));

        Assert.That(Of<MemberRoleSetV1>().Last().PreviousRoleId, Is.EqualTo("member"));
    }

    [Test]
    public void A_role_from_before_they_came_back_or_before_a_new_owner_changes_nothing()
    {
        const string second = "a1b2c3d4-0000-4000-8000-000000000002";
        var removal = Created.AddHours(2);
        Create();
        Invite();
        Accept();
        Send("remove-member", removal);
        Invite(removal.AddHours(1), new Dictionary<string, dynamic?> { ["InvitationId"] = second });
        Accept(removal.AddHours(2), new Dictionary<string, dynamic?> { ["InvitationId"] = second });

        Send("set-member-role", removal.AddHours(1));

        Assert.That(Of<MemberRoleSetV1>(), Is.Empty);
    }

    // ── A redelivery from before a later act changes nothing ──

    [Test]
    public void A_removal_redelivered_after_the_member_came_back_takes_nobody_out()
    {
        const string second = "a1b2c3d4-0000-4000-8000-000000000002";
        var removal = Created.AddHours(2);
        Create();
        Invite();
        Accept();
        Send("remove-member", removal);
        Invite(removal.AddHours(1), new Dictionary<string, dynamic?> { ["InvitationId"] = second });
        Accept(removal.AddHours(2), new Dictionary<string, dynamic?> { ["InvitationId"] = second });

        Send("remove-member", removal);

        Assert.That(Of<MemberRemovedV1>(), Has.Count.EqualTo(1));
        Send("remove-member", removal.AddHours(3));
        Assert.That(Of<MemberRemovedV1>(), Has.Count.EqualTo(2), "a new removal takes them out");
    }

    [Test]
    public void A_departure_redelivered_after_the_member_came_back_takes_nobody_out()
    {
        const string second = "a1b2c3d4-0000-4000-8000-000000000002";
        var departure = Created.AddHours(2);
        Create();
        Invite();
        Accept();
        Send("leave-workspace", departure);
        Invite(departure.AddHours(1), new Dictionary<string, dynamic?> { ["InvitationId"] = second });
        Accept(departure.AddHours(2), new Dictionary<string, dynamic?> { ["InvitationId"] = second });

        Send("leave-workspace", departure);

        Assert.That(Of<MemberLeftV1>(), Has.Count.EqualTo(1));
    }

    [Test]
    public void A_hand_over_redelivered_after_it_was_handed_back_hands_nothing()
    {
        var first = Created.AddHours(2);
        Create();
        Invite();
        Accept();
        Send("hand-over-workspace", first);
        Send("hand-over-workspace", first.AddHours(1), new Dictionary<string, dynamic?> { ["NewOwnerId"] = Owner, ["HandedBy"] = Maria });

        Send("hand-over-workspace", first);

        Assert.That(Of<WorkspaceHandedOverV1>().Select(h => h.ToOwnerId), Is.EqualTo(new[] { Maria, Owner }));
    }

    // ── Opening it: a name alone, under the id the platform minted ──

    [Test]
    public void Creating_opens_the_people_and_the_account_under_the_workspace_id_with_the_creator_as_owner()
    {
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual.json", new Dictionary<string, dynamic?> { ["UserId"] = Owner }, Created.AddMinutes(-1)));
        Create();

        var created = Of<WorkspaceCreatedV1>().Single();
        var account = Of<WorkspaceOnboardedV1>().Single();
        Assert.Multiple(() =>
        {
            Assert.That((created.Name, created.OwnerId, created.OwnerEmail, created.CreatedAt), Is.EqualTo(("Acme Robotics", Owner, (string?)"owner@example.com", Created)));
            Assert.That((account.Name, account.OwnerId, account.CreatedAt), Is.EqualTo(("Acme Robotics", Owner, Created)));
            foreach (var metadata in new[] { created.Metadata, account.Metadata })
            {
                Assert.That(metadata["$correlationId"], Is.EqualTo(Workspace), "the workspace's own stream");
                Assert.That(metadata["tenant-id"], Is.EqualTo(Workspace), "the workspace's partition, whatever route it came in on");
            }
            Assert.That(Events.Select(e => e.GetType().Name), Is.EqualTo(new[] { nameof(WorkspaceCreatedV1), nameof(WorkspaceOnboardedV1) }), "the people first, then the account");
            Assert.That(_repo.EventStore[Owner].Select(e => e.GetType().Name), Is.EqualTo(new[] { nameof(IndividualOnboardedV1) }), "nothing lands on the creator's own stream");
        });
    }

    [Test]
    public void Creating_again_adds_nothing()
    {
        Create();
        Create();
        Create(new Dictionary<string, dynamic?> { ["Name"] = "Acme Robotics (again)" }, Created.AddMinutes(5));

        Assert.That(Events, Has.Count.EqualTo(2));
    }

    [Test]
    public void The_id_written_in_upper_case_keys_the_stream_in_its_canonical_lower_case()
    {
        Create(new Dictionary<string, dynamic?> { ["CorrelationId"] = Workspace.ToUpperInvariant() });

        Assert.That(_repo.EventStore.Keys, Is.EqualTo(new[] { Workspace }));
        Assert.That(Events, Has.Count.EqualTo(2));
    }

    [Test]
    public void An_id_the_platform_did_not_mint_is_refused_by_name()
    {
        // The schema refuses what is not a UUID; the mapper refuses the empty UUID and a missing id. Each names the field: there is no stream to put it on.
        foreach (var id in new dynamic?[] { "acme", "", Guid.Empty.ToString(), null })
        {
            var refusal = Assert.Throws<ArgumentException>(() => Create(new Dictionary<string, dynamic?> { ["CorrelationId"] = id }), $"id {id ?? "null"}");
            Assert.That(refusal!.Message, Does.Contain("CorrelationId"));
        }
        Assert.That(_repo.EventStore, Is.Empty);
    }

    [Test]
    public void A_workspace_never_takes_over_an_account_that_already_holds_its_id()
    {
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual.json", new Dictionary<string, dynamic?> { ["UserId"] = Workspace }, Created));
        Create();

        Assert.That(Events.Select(e => e.GetType().Name), Is.EqualTo(new[] { nameof(IndividualOnboardedV1) }), "the person's account stands; the workspace is not opened over it");
    }

    [Test]
    public void A_name_that_is_not_usable_or_no_creator_opens_nothing()
    {
        // The aggregates' own guards, behind the schema's: a payload the schema refuses never reaches them, and the guards still hold for one that did.
        _sut = Bare();
        Create(new Dictionary<string, dynamic?> { ["Name"] = "\u0007  " });
        Create(new Dictionary<string, dynamic?> { ["Name"] = new string('n', Workspaces.NameMaxLength + 1) });
        Create(new Dictionary<string, dynamic?> { ["TenantId"] = "" });

        Assert.That(_repo.EventStore, Is.Empty);
    }

    [Test]
    public void A_crash_between_the_two_saves_of_a_creation_is_healed_by_the_redelivery()
    {
        _repo.FailOnSave = 2;   // the account's save dies: the process goes down mid-act, the message comes back
        Assert.Throws<InvalidOperationException>(() => Create());
        Assert.That(Events.Select(e => e.GetType().Name), Is.EqualTo(new[] { nameof(WorkspaceCreatedV1) }));
        _repo.FailOnSave = null;

        Create();

        Assert.That(Events.Select(e => e.GetType().Name), Is.EqualTo(new[] { nameof(WorkspaceCreatedV1), nameof(WorkspaceOnboardedV1) }));
    }

    [Test]
    public void A_workspace_takes_no_api_key_and_close_account_does_not_close_it()
    {
        Create();
        Send("generate-api-key", Created.AddMinutes(10), new Dictionary<string, dynamic?> { ["TenantId"] = Workspace });
        Send("close-account", Created.AddMinutes(20), new Dictionary<string, dynamic?> { ["TenantId"] = Workspace });

        Assert.That(Of<ApiKeyGeneratedV2>(), Is.Empty, "its shared key is a later slice");
        Assert.That(Of<AccountClosedV1>(), Is.Empty, "it would leave its people open: close-workspace closes both");
    }

    [Test]
    public void A_registration_approved_for_a_workspace_completes_with_no_key_on_it()
    {
        Create();
        var later = new Worker(_repo, new WorkerOptions { UtcNow = () => Created.AddMinutes(2), MintUserCode = () => "CDFGHJKM" }, NullLogger.Instance, SchemaCatalogue.FromDirectory());
        later.Process(Helpers.BuildCloudRequest("./PayloadSamples/request-registration.json", [], Created.AddMinutes(2)));
        later.Process(Helpers.BuildCloudRequest("./PayloadSamples/approve-registration.json", new Dictionary<string, dynamic?> { ["TenantId"] = Workspace }, Created.AddMinutes(3)));
        later.Process(Helpers.BuildCloudRequest("./PayloadSamples/claim-registration.json", new Dictionary<string, dynamic?> { ["TenantId"] = Workspace }, Created.AddMinutes(4)));

        Assert.That(Of<ApiKeyGeneratedV2>(), Is.Empty);
        Assert.That(_repo.EventStore["9d2f7b1e-3c4a-4e5f-8a6b-7c8d9e0f1a2b"].Last(), Is.TypeOf<RegistrationClaimedV1>());
    }

    [Test]
    public void A_workspace_is_created_with_no_billing_identity_and_takes_one_later_changing_it_whole()
    {
        Create();
        var first = new Dictionary<string, dynamic?>
        {
            ["TenantId"] = Workspace, ["LegalName"] = "Acme Robotics Ltd", ["RegistrationNumber"] = "GB123456789",
            ["AddressLines"] = new List<string> { "1 Foundry Lane", "Sheffield", "S1 2AB" }, ["Country"] = "GB", ["BillingEmail"] = "invoices@acme.example"
        };
        Send("set-billing-identity", Created.AddHours(1), first);
        Send("set-billing-identity", Created.AddHours(2), first);
        Assert.That(Of<BillingIdentitySetV1>(), Has.Count.EqualTo(1), "the same identity again changes nothing");

        var moved = new Dictionary<string, dynamic?>(first) { ["AddressLines"] = new List<string> { "2 Foundry Lane", "Sheffield", "S1 2AB" } };
        Send("set-billing-identity", Created.AddHours(3), moved);
        Assert.That(Of<BillingIdentitySetV1>().Last().AddressLines[0], Is.EqualTo("2 Foundry Lane"));
    }

    [Test]
    public void Its_people_and_its_account_rebuild_from_the_stream_they_share()
    {
        Create();
        Invite();
        var account = _repo.GetById<Domain.Aggregates.ManagingAccount>(Workspace);
        var people = _repo.GetById<Domain.Aggregates.Collaborating>(Workspace);

        Assert.That((account.AggregateId, people.AggregateId), Is.EqualTo((Workspace, Workspace)));
        Assert.That(account.UncommitedEvents().Concat(people.UncommitedEvents()), Is.Empty);
    }

    // ── Inviting: by email, by a member, for fourteen days ──

    [Test]
    public void A_member_invites_an_email_which_waits_fourteen_days_in_the_member_role()
    {
        Create();
        Invite();

        var invited = Of<MemberInvitedV1>().Single();
        Assert.Multiple(() =>
        {
            Assert.That(invited.Email, Is.EqualTo("maria@example.com"));
            Assert.That(invited.WorkspaceName, Is.EqualTo("Acme Robotics"));
            Assert.That(invited.InvitedBy, Is.EqualTo(Owner));
            Assert.That(invited.Role, Is.EqualTo("member"), "the role is there from the first day, so the later roles need no new event");
            Assert.That(invited.ExpiresAt, Is.EqualTo(Created.AddMinutes(5) + TimeSpan.FromDays(14)));
            Assert.That(invited.Metadata["tenant-id"], Is.EqualTo(Workspace));
        });
    }

    [Test]
    public void Nobody_outside_invites_and_an_email_waiting_or_already_in_is_not_invited_again()
    {
        Create();
        Invite(values: new Dictionary<string, dynamic?> { ["InvitedBy"] = Maria });
        Assert.That(Of<MemberInvitedV1>(), Is.Empty, "a stranger");

        Invite();
        Invite(Created.AddMinutes(6), new Dictionary<string, dynamic?> { ["InvitationId"] = "a1b2c3d4-0000-4000-8000-000000000002", ["Email"] = "MARIA@example.com" });
        Assert.That(Of<MemberInvitedV1>(), Has.Count.EqualTo(1), "already waiting");

        Invite(Created.AddMinutes(7), new Dictionary<string, dynamic?> { ["InvitationId"] = "a1b2c3d4-0000-4000-8000-000000000003", ["Email"] = "owner@example.com" });
        Assert.That(Of<MemberInvitedV1>(), Has.Count.EqualTo(1), "already a member");
    }

    [Test]
    public void An_address_whose_invitation_expired_may_be_invited_again()
    {
        Create();
        Invite();
        Invite(Created.AddMinutes(5) + Workspaces.InvitationTtl, new Dictionary<string, dynamic?> { ["InvitationId"] = "a1b2c3d4-0000-4000-8000-000000000002" });

        Assert.That(Of<MemberInvitedV1>(), Has.Count.EqualTo(2));
    }

    [Test]
    public void A_workspace_holds_fifty_people_and_fifty_waiting_invitations()
    {
        Create();
        static string Id(int i) => $"a1b2c3d4-0000-4000-8000-{i:D12}";
        void InviteNumber(int i, DateTime at) =>
            Invite(at, new Dictionary<string, dynamic?> { ["InvitationId"] = Id(i), ["Email"] = $"person{i}@example.com" });

        for (var i = 1; i <= Workspaces.MaxPendingInvitations + 1; i++) InviteNumber(i, Created.AddMinutes(i));
        Assert.That(Of<MemberInvitedV1>(), Has.Count.EqualTo(Workspaces.MaxPendingInvitations), "the fifty-first waits for none");

        // The owner plus 49 joined: full, so the waiting invitation cannot bring a fifty-first person, and none is sent.
        for (var i = 1; i < Workspaces.MaxMembers; i++)
            Accept(Created.AddHours(2), new Dictionary<string, dynamic?> { ["InvitationId"] = Id(i), ["MemberId"] = $"6f2a1c4e-3333-4bbb-9ccc-{i:D12}", ["MemberEmail"] = $"person{i}@example.com" });
        Assert.That(Of<MemberJoinedV1>(), Has.Count.EqualTo(Workspaces.MaxMembers - 1));
        Accept(Created.AddHours(2), new Dictionary<string, dynamic?> { ["InvitationId"] = Id(50), ["MemberId"] = "6f2a1c4e-3333-4bbb-9ccc-000000000050", ["MemberEmail"] = "person50@example.com" });
        Assert.That(Of<MemberJoinedV1>(), Has.Count.EqualTo(Workspaces.MaxMembers - 1), "full: the last one waiting cannot join");
        InviteNumber(99, Created.AddHours(3));
        Assert.That(Of<MemberInvitedV1>(), Has.Count.EqualTo(Workspaces.MaxPendingInvitations), "full: nobody more is invited");
    }

    // ── Answering: only the account with the invited email, only while it waits ──

    [Test]
    public void The_account_with_the_invited_email_joins_and_then_invites_too()
    {
        Create();
        Invite();
        Accept();

        var joined = Of<MemberJoinedV1>().Single();
        Assert.That((joined.MemberId, joined.Email, joined.Role), Is.EqualTo((Maria, "maria@example.com", "member")));

        Invite(Created.AddHours(2), new Dictionary<string, dynamic?> { ["InvitationId"] = "a1b2c3d4-0000-4000-8000-000000000005", ["Email"] = "luca@example.com", ["InvitedBy"] = Maria });
        Assert.That(Of<MemberInvitedV1>().Last().InvitedBy, Is.EqualTo(Maria), "any member invites");
    }

    [Test]
    public void Another_email_a_late_answer_or_a_second_answer_joins_nobody()
    {
        Create();
        Invite();
        Accept(values: new Dictionary<string, dynamic?> { ["MemberEmail"] = "someone@else.com" });
        Accept(Created.AddMinutes(5) + Workspaces.InvitationTtl);
        Assert.That(Of<MemberJoinedV1>(), Is.Empty);

        Accept();
        Accept(Created.AddHours(2));
        Assert.That(Of<MemberJoinedV1>(), Has.Count.EqualTo(1));
    }

    [Test]
    public void A_declined_or_withdrawn_invitation_can_no_longer_be_accepted()
    {
        Create();
        Invite();
        Send("decline-invitation", Created.AddMinutes(20), new Dictionary<string, dynamic?> { ["MemberEmail"] = "someone@else.com" });
        Assert.That(Of<InvitationDeclinedV1>(), Is.Empty, "only the address invited declines");
        Send("decline-invitation", Created.AddMinutes(30));
        Accept();
        Assert.That(Of<InvitationDeclinedV1>(), Has.Count.EqualTo(1));
        Assert.That(Of<MemberJoinedV1>(), Is.Empty);

        const string second = "a1b2c3d4-0000-4000-8000-000000000006";
        Invite(Created.AddMinutes(40), new Dictionary<string, dynamic?> { ["InvitationId"] = second });
        Send("cancel-invitation", Created.AddMinutes(44), new Dictionary<string, dynamic?> { ["InvitationId"] = second, ["CancelledBy"] = Maria });
        Assert.That(Of<InvitationCancelledV1>(), Is.Empty, "only a member withdraws");
        Send("cancel-invitation", Created.AddMinutes(45), new Dictionary<string, dynamic?> { ["InvitationId"] = second });
        Accept(values: new Dictionary<string, dynamic?> { ["InvitationId"] = second });
        Assert.That(Of<InvitationCancelledV1>().Single().CancelledBy, Is.EqualTo(Owner));
        Assert.That(Of<MemberJoinedV1>(), Is.Empty);
    }

    [Test]
    public void A_redelivered_invitation_never_brings_back_one_that_was_answered_or_withdrawn()
    {
        Create();
        Invite();
        Send("decline-invitation", Created.AddMinutes(30));
        Invite(Created.AddMinutes(31));
        Accept(Created.AddMinutes(32));

        Assert.That(Of<MemberInvitedV1>(), Has.Count.EqualTo(1), "the same invitation id, redelivered after the answer");
        Assert.That(Of<MemberJoinedV1>(), Is.Empty);
    }

    [Test]
    public void Commands_for_a_workspace_that_was_never_created_add_nothing()
    {
        foreach (var sample in new[] { "invite-member", "accept-invitation", "decline-invitation", "cancel-invitation", "remove-member", "leave-workspace", "hand-over-workspace", "close-workspace" })
            Send(sample, Created);

        Assert.That(_repo.EventStore, Is.Empty);
    }

    // ── Who goes: the owner removes, a member leaves, the last one out closes it ──

    [Test]
    public void Only_the_owner_removes_never_themselves_and_a_removed_member_invites_no_more()
    {
        Create();
        Invite();
        Accept();

        const string luca = "6f2a1c4e-3333-4bbb-9ccc-000000000003";
        const string lucas = "a1b2c3d4-0000-4000-8000-000000000009";
        Invite(Created.AddHours(1), new Dictionary<string, dynamic?> { ["InvitationId"] = lucas, ["Email"] = "luca@example.com" });
        Accept(Created.AddHours(1).AddMinutes(5), new Dictionary<string, dynamic?> { ["InvitationId"] = lucas, ["MemberId"] = luca, ["MemberEmail"] = "luca@example.com" });
        Send("remove-member", Created.AddHours(2), new Dictionary<string, dynamic?> { ["RemovedBy"] = Maria, ["MemberId"] = luca });
        Send("remove-member", Created.AddHours(2), new Dictionary<string, dynamic?> { ["RemovedBy"] = Maria, ["MemberId"] = Owner });
        Send("remove-member", Created.AddHours(2), new Dictionary<string, dynamic?> { ["MemberId"] = Owner });
        Assert.That(Of<MemberRemovedV1>(), Is.Empty, "a member removes nobody; the owner never removes themselves");

        Send("remove-member", Created.AddHours(3));
        Assert.That(Of<MemberRemovedV1>().Single().MemberId, Is.EqualTo(Maria));

        Invite(Created.AddHours(4), new Dictionary<string, dynamic?> { ["InvitationId"] = "a1b2c3d4-0000-4000-8000-000000000007", ["Email"] = "joan@example.com", ["InvitedBy"] = Maria });
        Assert.That(Of<MemberInvitedV1>(), Has.Count.EqualTo(2), "Maria's invitation and Luca's, none from Maria after she was removed");
    }

    [Test]
    public void The_owner_leaves_only_alone_and_the_last_one_out_closes_the_workspace_and_its_account()
    {
        Create();
        Invite();
        Accept();

        Send("leave-workspace", Created.AddHours(2), new Dictionary<string, dynamic?> { ["MemberId"] = Owner });
        Assert.That(Of<WorkspaceClosedV1>().Concat<Evento.Event>(Of<MemberLeftV1>()), Is.Empty, "not while Maria is in it");

        Send("leave-workspace", Created.AddHours(3));
        Assert.That(Of<MemberLeftV1>().Single().MemberId, Is.EqualTo(Maria));
        Send("leave-workspace", Created.AddHours(4), new Dictionary<string, dynamic?> { ["MemberId"] = Owner });
        Assert.That(Of<WorkspaceClosedV1>().Single().ClosedBy, Is.EqualTo(Owner), "alone, the owner's leaving closes it");
        Assert.That(Of<AccountClosedV1>().Single().Reason, Is.EqualTo("the last member left"), "and its account with it");
    }

    [Test]
    public void The_owner_hands_over_to_a_member_who_owns_it_from_then_on_and_the_former_owner_stays_a_member()
    {
        Create();
        Invite();
        Accept();

        Send("hand-over-workspace", Created.AddHours(2), new Dictionary<string, dynamic?> { ["HandedBy"] = Maria, ["NewOwnerId"] = Maria });
        Send("hand-over-workspace", Created.AddHours(2), new Dictionary<string, dynamic?> { ["NewOwnerId"] = Owner });
        Send("hand-over-workspace", Created.AddHours(2), new Dictionary<string, dynamic?> { ["NewOwnerId"] = "6f2a1c4e-9999-4bbb-9ccc-000000000009" });
        Assert.That(Of<WorkspaceHandedOverV1>(), Is.Empty, "only the owner, to someone else who is in it");

        Send("hand-over-workspace", Created.AddHours(3));
        var handed = Of<WorkspaceHandedOverV1>().Single();
        Assert.That((handed.FromOwnerId, handed.ToOwnerId), Is.EqualTo((Owner, Maria)));

        Send("remove-member", Created.AddHours(4), new Dictionary<string, dynamic?> { ["RemovedBy"] = Owner, ["MemberId"] = Maria });
        Assert.That(Of<MemberRemovedV1>(), Is.Empty, "the former owner removes nobody");
        Send("leave-workspace", Created.AddHours(5), new Dictionary<string, dynamic?> { ["MemberId"] = Owner });
        Assert.That(Of<MemberLeftV1>().Single().MemberId, Is.EqualTo(Owner), "and may leave, a member now");
        Send("close-workspace", Created.AddHours(6), new Dictionary<string, dynamic?> { ["ClosedBy"] = Maria });
        Assert.That(Of<WorkspaceClosedV1>().Single().ClosedBy, Is.EqualTo(Maria), "the new owner closes it");
    }

    // ── Closing: for good, the people and the account in one act ──

    [Test]
    public void Only_the_owner_closes_and_the_account_closes_with_it_after_which_nothing_moves()
    {
        Create();
        Invite();
        Accept();

        Send("close-workspace", Created.AddHours(2), new Dictionary<string, dynamic?> { ["ClosedBy"] = Maria });
        Assert.That(Of<WorkspaceClosedV1>(), Is.Empty);

        Send("close-workspace", Created.AddHours(3));
        Send("close-workspace", Created.AddHours(4));
        Assert.That(Of<WorkspaceClosedV1>(), Has.Count.EqualTo(1));
        Assert.That(Of<AccountClosedV1>().Single().Reason, Is.EqualTo("Done with it"));

        Invite(Created.AddHours(5), new Dictionary<string, dynamic?> { ["InvitationId"] = "a1b2c3d4-0000-4000-8000-000000000008", ["Email"] = "luca@example.com" });
        Send("leave-workspace", Created.AddHours(5));
        Send("hand-over-workspace", Created.AddHours(5));
        Assert.That(Of<MemberInvitedV1>(), Has.Count.EqualTo(1));
        Assert.That(Of<MemberLeftV1>(), Is.Empty);
        Assert.That(Of<WorkspaceHandedOverV1>(), Is.Empty);
    }

    [Test]
    public void A_crash_between_the_two_saves_of_a_close_is_healed_by_the_redelivery()
    {
        Create();
        _repo.FailOnSave = 2;   // the close's second save dies: the process goes down mid-act, the message comes back
        Assert.Throws<InvalidOperationException>(() => Send("close-workspace", Created.AddHours(3)));
        _repo.FailOnSave = null;
        Send("close-workspace", Created.AddHours(3));

        Assert.That(Of<WorkspaceClosedV1>(), Has.Count.EqualTo(1));
        Assert.That(Of<AccountClosedV1>(), Has.Count.EqualTo(1), "the account closes with the workspace, whichever save the crash fell between");
    }

    [Test]
    public void A_crash_between_the_two_saves_of_the_last_one_out_is_healed_by_the_redelivery()
    {
        Create();
        var alone = new Dictionary<string, dynamic?> { ["MemberId"] = Owner };
        _repo.FailOnSave = 2;   // the leave's second save dies: the process goes down mid-act, the message comes back
        Assert.Throws<InvalidOperationException>(() => Send("leave-workspace", Created.AddHours(3), alone));
        _repo.FailOnSave = null;
        Send("leave-workspace", Created.AddHours(3), alone);

        Assert.That(Of<WorkspaceClosedV1>(), Has.Count.EqualTo(1));
        Assert.That(Of<AccountClosedV1>(), Has.Count.EqualTo(1), "the account closes with the workspace, whichever save the crash fell between");
    }

    [Test]
    public void Who_sent_it_is_in_the_metadata_of_what_it_records()
    {
        Create(new Dictionary<string, dynamic?> { [Sender.IdField] = Owner, [Sender.KindField] = "person" });

        Assert.That((Of<WorkspaceCreatedV1>().Single().Metadata[Sender.IdKey], Of<WorkspaceOnboardedV1>().Single().Metadata[Sender.KindKey]), Is.EqualTo((Owner, "person")));
    }
}
