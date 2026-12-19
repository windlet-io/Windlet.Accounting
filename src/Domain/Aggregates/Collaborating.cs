using Domain.Commands;
using Domain.Events;
using Domain.Services;
using Evento;

namespace Domain.Aggregates;

/// <summary>
/// A workspace's people (Windlet.Ui#93, Sudio's pattern): who owns it, who is in it, who is invited. Stream key = the
/// workspace id, which is also the id of the workspace's own ACCOUNT (a ManagingAccount onboarded as a workspace): what the
/// workspace holds lives there, the people live here. The owner is the person who created it, or the member they handed it
/// to. Any member invites; an invitation names an email and is accepted by the account that has that email; only the owner
/// removes a member, sets a member's role, hands it over or closes the workspace; the owner leaves only alone, which closes it. Who acted is always
/// the caller (the edge writes it from the credential).
/// Every guard is a silent no-op, as in every aggregate here: the edge says no in words first.
/// </summary>
public class Collaborating : AggregateBase
{
    private string _id = string.Empty;
    public override string AggregateId => _id;

    private string _name = string.Empty;
    private string _ownerId = string.Empty;
    private bool _closed;
    private readonly Dictionary<string, string> _members = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (string Email, DateTime ExpiresAt, string? InvitedByEmail, DateTime InvitedAt)> _invitations = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Every invitation id ever issued here, answered or not: a redelivered invite must never bring one back.</summary>
    private readonly HashSet<string> _issued = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>When each person now in it joined, and when its owner became one: a command stamped no later speaks of an earlier time, so it is a redelivery.</summary>
    private readonly Dictionary<string, DateTime> _joinedAt = new(StringComparer.Ordinal);
    private DateTime _ownerSince;
    /// <summary>The role of each person given one by the owner; anyone else in it, the owner apart, is a member.</summary>
    private readonly Dictionary<string, string> _roles = new(StringComparer.Ordinal);
    /// <summary>When each person's role last changed: a command older than that is a redelivery of one replaced since.</summary>
    private readonly Dictionary<string, DateTime> _roleSetAt = new(StringComparer.Ordinal);
    /// <summary>The invitations whose email went out or was refused for good: neither is sent again.</summary>
    private readonly HashSet<string> _emailed = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>The idle stretches each person was emailed of, or refused for good (<see cref="IdleNodeEmails.KeyOf"/>): neither is sent again.</summary>
    private readonly HashSet<string> _idleMailed = new(StringComparer.Ordinal);
    /// <summary>The directory the workspace is entered through, or null (Windlet.Ui#41), and when that last changed.</summary>
    private (string Provider, string Directory)? _directory;
    private DateTime _directoryAt;
    /// <summary>Whose account each identity of a directory is, kept when it is disconnected: the same directory connected again finds its people.</summary>
    private readonly Dictionary<(string Provider, string Directory, string Subject), string> _identities = new();
    /// <summary>Everyone the owner removed who has not come back, with the email they had here and when: the directory alone does not let them in again.</summary>
    private readonly Dictionary<string, (string Email, DateTime At)> _removed = new(StringComparer.Ordinal);
    private bool Exists => _id.Length > 0;

    public Collaborating()
    {
        RegisterTransition<WorkspaceCreatedV1>(Apply);
        RegisterTransition<MemberInvitedV1>(Apply);
        RegisterTransition<MemberJoinedV1>(Apply);
        RegisterTransition<InvitationDeclinedV1>(Apply);
        RegisterTransition<InvitationCancelledV1>(Apply);
        RegisterTransition<MemberRemovedV1>(Apply);
        RegisterTransition<MemberLeftV1>(Apply);
        RegisterTransition<WorkspaceClosedV1>(Apply);
        RegisterTransition<WorkspaceHandedOverV1>(Apply);
        RegisterTransition<MemberRoleSetV1>(Apply);
        RegisterTransition<DirectoryConnectedV1>(Apply);
        RegisterTransition<DirectoryDisconnectedV1>(Apply);
        RegisterTransition<MemberIdentityLinkedV1>(Apply);
        RegisterTransition<MemberAdmittedV1>(Apply);
        RegisterTransition<InvitationEmailedV1>(Apply);
        RegisterTransition<InvitationEmailRejectedV1>(Apply);
        RegisterTransition<IdleNodeEmailedV1>(evt => _idleMailed.Add(IdleNodeEmails.KeyOf(evt.Node, evt.Since, evt.MemberId)));
        RegisterTransition<IdleNodeEmailRejectedV1>(evt => _idleMailed.Add(IdleNodeEmails.KeyOf(evt.Node, evt.Since, evt.MemberId)));
    }

    public static Collaborating Create() => new();

    private void Apply(WorkspaceCreatedV1 evt)
    {
        _id = evt.Metadata["$correlationId"];
        _name = evt.Name;
        _ownerId = evt.OwnerId;
        _members[evt.OwnerId] = evt.OwnerEmail ?? string.Empty;
        _joinedAt[evt.OwnerId] = evt.CreatedAt;
        _ownerSince = evt.CreatedAt;
    }

    private void Apply(MemberInvitedV1 evt)
    {
        _invitations[evt.InvitationId] = (evt.Email, evt.ExpiresAt, evt.InvitedByEmail, evt.InvitedAt);
        _issued.Add(evt.InvitationId);
    }

    private void Apply(MemberJoinedV1 evt)
    {
        _invitations.Remove(evt.InvitationId);
        _members[evt.MemberId] = evt.Email;
        _joinedAt[evt.MemberId] = evt.JoinedAt;
        _removed.Remove(evt.MemberId);
    }

    private void Apply(MemberAdmittedV1 evt)
    {
        _members[evt.MemberId] = evt.Email;
        _joinedAt[evt.MemberId] = evt.AdmittedAt;
        _removed.Remove(evt.MemberId);
    }

    private void Apply(DirectoryConnectedV1 evt) => (_directory, _directoryAt) = ((evt.Provider, evt.Directory), evt.ConnectedAt);
    private void Apply(DirectoryDisconnectedV1 evt) => (_directory, _directoryAt) = (null, evt.DisconnectedAt);

    private void Apply(MemberIdentityLinkedV1 evt) => _identities[(evt.Provider, evt.Directory, evt.Subject)] = evt.MemberId;

    private void Apply(InvitationDeclinedV1 evt) => _invitations.Remove(evt.InvitationId);
    private void Apply(InvitationCancelledV1 evt) => _invitations.Remove(evt.InvitationId);
    private void Apply(MemberRemovedV1 evt)
    {
        _removed[evt.MemberId] = (_members.GetValueOrDefault(evt.MemberId, string.Empty), evt.RemovedAt);
        Gone(evt.MemberId);
    }

    private void Apply(MemberLeftV1 evt) => Gone(evt.MemberId);

    private void Gone(string member)
    {
        _members.Remove(member);
        _roles.Remove(member);
    }

    private void Apply(MemberRoleSetV1 evt)
    {
        _roles[evt.MemberId] = evt.RoleId;
        _roleSetAt[evt.MemberId] = evt.SetAt;
    }

    private void Apply(WorkspaceClosedV1 evt) => _closed = true;
    private void Apply(InvitationEmailedV1 evt) => _emailed.Add(evt.InvitationId);
    private void Apply(InvitationEmailRejectedV1 evt) => _emailed.Add(evt.InvitationId);
    private void Apply(WorkspaceHandedOverV1 evt)
    {
        _ownerId = evt.ToOwnerId;
        _ownerSince = evt.HandedOverAt;
        _roles.Remove(evt.FromOwnerId);
        _roles.Remove(evt.ToOwnerId);
    }

    /// <summary>
    /// Opens the workspace with its creator as owner. A redelivery finds it open and adds nothing. Refused silently: an id that
    /// is not the platform's, no creator, a name that is empty or longer than <see cref="Workspaces.NameMaxLength"/> once cleaned.
    /// </summary>
    public void Create(CreateWorkspace cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (Exists) return;
        if (!Workspaces.IsCanonicalId(cmd.Metadata["$correlationId"])) return;
        var owner = Workspaces.Person(cmd.TenantId);
        var name = InputText.Sanitise(cmd.Name, Workspaces.NameMaxLength);
        if (owner is null || name is null) return;
        RaiseEvent(new WorkspaceCreatedV1(name, owner, Emails.Normalise(cmd.OwnerEmail), CommandTime.AppliesOf(cmd.Metadata) ?? utcNow, cmd.Metadata));
    }

    /// <summary>
    /// A member invites an email. Nothing is raised for: a closed workspace, an inviter who is not a member, an invitation id
    /// ever used here, even one since answered or withdrawn (a redelivery), an email that is not one, an email a member already has, an email already waiting on an
    /// invitation that has not expired, a workspace at <see cref="Workspaces.MaxMembers"/> people or
    /// <see cref="Workspaces.MaxPendingInvitations"/> waiting invitations. It waits <see cref="Workspaces.InvitationTtl"/>.
    /// </summary>
    public void Invite(InviteMember cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (!Exists || _closed) return;
        if (Workspaces.Person(cmd.InvitedBy) is not { } inviter || !_members.ContainsKey(inviter)) return;
        if (Workspaces.CanonicalId(cmd.InvitationId) is not { } invitation || _issued.Contains(invitation)) return;
        if (Emails.Normalise(cmd.Email) is not { } email) return;
        if (_members.Values.Contains(email, StringComparer.Ordinal)) return;
        var at = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        var waiting = _invitations.Values.Where(i => i.ExpiresAt > at).ToList();
        if (waiting.Any(i => i.Email == email)) return;
        if (waiting.Count >= Workspaces.MaxPendingInvitations || _members.Count >= Workspaces.MaxMembers) return;
        RaiseEvent(new MemberInvitedV1(invitation, email, _name, inviter, Emails.Normalise(cmd.InvitedByEmail), Workspaces.MemberRole, at, at + Workspaces.InvitationTtl, cmd.Metadata));
    }

    /// <summary>
    /// The invited person joins. Nothing is raised for: a closed workspace, an invitation that is not waiting (answered,
    /// withdrawn, never made), one that has expired, one made before the owner removed them, an account whose email is not the one invited, a person already in, a full workspace.
    /// </summary>
    public void Accept(AcceptInvitation cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (!Exists || _closed) return;
        if (!_invitations.TryGetValue(cmd.InvitationId ?? string.Empty, out var invitation)) return;
        var at = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        if (at >= invitation.ExpiresAt) return;
        if (Workspaces.Person(cmd.MemberId) is not { } member || _members.ContainsKey(member)) return;
        if (_removed.TryGetValue(member, out var removed) && invitation.InvitedAt <= removed.At) return;
        if (Emails.Normalise(cmd.MemberEmail) != invitation.Email) return;
        if (_members.Count >= Workspaces.MaxMembers) return;
        RaiseEvent(new MemberJoinedV1(cmd.InvitationId!.ToLowerInvariant(), member, invitation.Email, Workspaces.MemberRole, at, cmd.Metadata));
    }

    /// <summary>The invited person says no: only the account whose email was invited, only while the invitation waits.</summary>
    public void Decline(DeclineInvitation cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (!Exists || _closed) return;
        if (!_invitations.TryGetValue(cmd.InvitationId ?? string.Empty, out var invitation)) return;
        if (Emails.Normalise(cmd.MemberEmail) != invitation.Email) return;
        RaiseEvent(new InvitationDeclinedV1(cmd.InvitationId!.ToLowerInvariant(), CommandTime.AppliesOf(cmd.Metadata) ?? utcNow, cmd.Metadata));
    }

    /// <summary>Any member withdraws an invitation that is still waiting.</summary>
    public void Cancel(CancelInvitation cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (!Exists || _closed) return;
        if (Workspaces.Person(cmd.CancelledBy) is not { } by || !_members.ContainsKey(by)) return;
        if (!_invitations.ContainsKey(cmd.InvitationId ?? string.Empty)) return;
        RaiseEvent(new InvitationCancelledV1(cmd.InvitationId!.ToLowerInvariant(), by, CommandTime.AppliesOf(cmd.Metadata) ?? utcNow, cmd.Metadata));
    }

    /// <summary>
    /// Only the owner removes, and never themselves: the owner hands the workspace over, closes it, or leaves it alone. A removal
    /// stamped no later than the member's join is a redelivery of one from before they came back, and takes nobody out.
    /// </summary>
    public void Remove(RemoveMember cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (!Exists || _closed) return;
        if (Workspaces.Person(cmd.RemovedBy) != _ownerId) return;
        if (Workspaces.Person(cmd.MemberId) is not { } member || member == _ownerId || !_members.ContainsKey(member)) return;
        var at = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        if (at <= _joinedAt[member]) return;
        RaiseEvent(new MemberRemovedV1(member, _ownerId, at, cmd.Metadata));
    }

    /// <summary>
    /// A member leaves on their own word. The owner leaves only when nobody else is in it, and then the workspace closes: the last
    /// one out closes it. With others in it the owner hands it over (hand-over-workspace) or closes it. A departure stamped no later
    /// than the member's join is a redelivery of one from before they came back.
    /// </summary>
    public void Leave(LeaveWorkspace cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (!Exists || _closed) return;
        if (Workspaces.Person(cmd.MemberId) is not { } member || !_members.ContainsKey(member)) return;
        var at = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        if (at <= _joinedAt[member]) return;
        if (member != _ownerId) RaiseEvent(new MemberLeftV1(member, at, cmd.Metadata));
        else if (_members.Count == 1) RaiseEvent(new WorkspaceClosedV1(_ownerId, at, cmd.Metadata));
    }

    /// <summary>
    /// The owner hands the workspace to a member: only the owner, only to someone already in it and not themselves, never once it
    /// is closed. The former owner stays a member; nothing of the account changes. One stamped no later than the owner became owner, or
    /// the member joined, is a redelivery of one from before: it hands nothing back.
    /// </summary>
    public void HandOver(HandOverWorkspace cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (!Exists || _closed) return;
        if (Workspaces.Person(cmd.HandedBy) != _ownerId) return;
        if (Workspaces.Person(cmd.NewOwnerId) is not { } to || to == _ownerId || !_members.ContainsKey(to)) return;
        var at = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        if (at <= _ownerSince || at <= _joinedAt[to]) return;
        RaiseEvent(new WorkspaceHandedOverV1(_ownerId, to, at, cmd.Metadata));
    }

    /// <summary>
    /// The owner sets a member's role. Nothing is raised for: a closed workspace, a sender who is not the owner, the owner's own role, someone
    /// not in it, a role <see cref="Workspaces.IsAssignable"/> refuses, the role they hold. One stamped no later than they joined or
    /// the owner became owner, or older than the last change of their role, is a redelivery of one from before.
    /// </summary>
    public void SetRole(SetMemberRole cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (!Exists || _closed) return;
        if (Workspaces.Person(cmd.SetBy) != _ownerId) return;
        if (Workspaces.Person(cmd.MemberId) is not { } member || member == _ownerId || !_members.ContainsKey(member)) return;
        if (!Workspaces.IsAssignable(cmd.RoleId)) return;
        var held = _roles.GetValueOrDefault(member, Workspaces.MemberRole);
        if (held == cmd.RoleId) return;
        var at = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        if (at <= _ownerSince || at <= _joinedAt[member]) return;
        if (_roleSetAt.TryGetValue(member, out var latest) && at < latest) return;
        RaiseEvent(new MemberRoleSetV1(member, cmd.RoleId, held, _ownerId, at, cmd.Metadata));
    }

    /// <summary>
    /// The workspace is entered through the owner's directory from now on, and the owner is who they are in it. Nothing is raised for: a
    /// closed workspace, anyone but the owner, a directory or a person not named, a workspace that has a directory (disconnected first), an
    /// identity another member signs in as, one stamped no later than the last change (a redelivery).
    /// </summary>
    public void Connect(ConnectDirectory cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (!Exists || _closed || _directory is not null) return;
        if (Workspaces.Person(cmd.ConnectedBy) != _ownerId) return;
        if (Directories.Named(cmd.Provider, cmd.Directory, cmd.Subject) is not { } identity) return;
        if (_identities.TryGetValue(identity, out var whose) && whose != _ownerId) return;
        var at = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        if (at <= _ownerSince || at <= _directoryAt) return;
        RaiseEvent(new DirectoryConnectedV1(identity.Provider, identity.Directory, _ownerId, at, cmd.Metadata));
        Link(identity, _ownerId, at, cmd.Metadata);
    }

    /// <summary>
    /// Someone of the workspace's directory signed in: they are a member, and who they are in it is kept. Someone in it already is only
    /// linked. An invitation waiting for them is taken up by it, so they join as by accepting it. Nothing is raised for: a closed workspace,
    /// another directory than its own or none, an identity another member signs in as, someone new to a workspace that takes in only the invited,
    /// someone the owner removed with no invitation made since, at the email they had here, still waiting, a workspace at <see cref="Workspaces.MaxMembers"/> people.
    /// </summary>
    public void Admit(AdmitMember cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (!Exists || _closed) return;
        if (Directories.Named(cmd.Provider, cmd.Directory, cmd.Subject) is not { } identity) return;
        if (_directory != (identity.Provider, identity.Directory)) return;
        if (Workspaces.Person(cmd.MemberId) is not { } member) return;
        if (_identities.TryGetValue(identity, out var whose) && whose != member) return;
        var at = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        if (!_members.ContainsKey(member))
        {
            if (_members.Count >= Workspaces.MaxMembers) return;
            if (_joinedAt.TryGetValue(member, out var before) && at <= before) return;
            var email = Emails.Normalise(cmd.MemberEmail) ?? string.Empty;
            var wasRemoved = _removed.TryGetValue(member, out var removed);
            var (invitation, invited) = _invitations.FirstOrDefault(i => i.Value.ExpiresAt > at && (wasRemoved ? i.Value.Email == removed.Email && i.Value.InvitedAt > removed.At : i.Value.Email == email));
            if (invitation is not null) RaiseEvent(new MemberJoinedV1(invitation.ToLowerInvariant(), member, invited.Email, Workspaces.MemberRole, at, cmd.Metadata));
            else if (!wasRemoved && !cmd.InvitedOnly) RaiseEvent(new MemberAdmittedV1(member, email, Workspaces.MemberRole, at, cmd.Metadata));
            else return;
        }
        Link(identity, member, at, cmd.Metadata);
    }

    private void Link((string Provider, string Directory, string Subject) identity, string member, DateTime at, IDictionary<string, string> metadata)
    {
        if (_identities.ContainsKey(identity)) return;
        RaiseEvent(new MemberIdentityLinkedV1(member, identity.Provider, identity.Directory, identity.Subject, at, metadata));
    }

    /// <summary>
    /// The workspace is entered through no directory any more: the owner's word, or an administrator's, the way back in when a directory
    /// no longer works. One stamped no later than it was connected is a redelivery of one from before.
    /// </summary>
    public void Disconnect(DisconnectDirectory cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (!Exists || _closed || _directory is not { } held) return;
        var administrator = cmd.Metadata.TryGetValue("sender-kind", out var kind) && kind == "admin";
        if (Workspaces.Person(cmd.DisconnectedBy) is not { } by || (by != _ownerId && !administrator)) return;
        var at = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        if (at <= _directoryAt) return;
        RaiseEvent(new DirectoryDisconnectedV1(held.Provider, held.Directory, by, at, cmd.Metadata));
    }

    /// <summary>Only the owner closes, once; nobody works in it afterwards. The Worker closes the workspace's account in the same act.</summary>
    public void Close(CloseWorkspace cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (!Exists || _closed) return;
        if (Workspaces.Person(cmd.ClosedBy) != _ownerId) return;
        RaiseEvent(new WorkspaceClosedV1(_ownerId, CommandTime.AppliesOf(cmd.Metadata) ?? utcNow, cmd.Metadata));
    }

    /// <summary>
    /// The email an invitation is due: still waiting, unexpired and not yet sent or refused; null otherwise. The Worker sends it, this
    /// aggregate does no I/O, and hands what came of it to <see cref="RecordInvitationEmail"/>.
    /// </summary>
    public EmailMessage? EmailFor(SendInvitationEmail cmd, string siteUrl, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (!Due(cmd, utcNow, out var invitation)) return null;
        return InvitationEmails.Compose(invitation.Email, _name, invitation.InvitedByEmail, invitation.ExpiresAt, siteUrl, _directory?.Provider);
    }

    /// <summary>
    /// The emails an idle node is due (Windlet.Ui#204): one to the owner and one to each admin, the people who bring its machines on and take
    /// them off, at the address each joined with, but for one already emailed or refused for this stretch or with no address. The
    /// Worker sends each, this aggregate does no I/O, and hands what came of it to <see cref="RecordIdleNodeEmail"/>. A workspace
    /// closed, or a command that names no node or a stretch that has not begun: none.
    /// </summary>
    public IReadOnlyList<(string MemberId, EmailMessage Message)> IdleNodeEmailsFor(SendIdleNodeEmail cmd, string siteUrl, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (!Exists || _closed || !IdleNodeEmails.Tellable(cmd, CommandTime.AppliesOf(cmd.Metadata) ?? utcNow)) return [];
        return IdleOwed(cmd)
            .OrderBy(m => m.Key, StringComparer.Ordinal)
            .Select(m => (m.Key, IdleNodeEmails.Compose(m.Value, cmd.Node, _name, cmd.Since, siteUrl)))
            .ToList();
    }

    /// <summary>The people owed a stretch's email with nothing recorded of it yet: the owner and the admins who have an address.</summary>
    private IEnumerable<KeyValuePair<string, string>> IdleOwed(SendIdleNodeEmail cmd) => _members
        .Where(m => m.Key == _ownerId || (_roles.TryGetValue(m.Key, out var role) && role == Workspaces.AdminRole))
        .Where(m => m.Value.Length > 0 && !_idleMailed.Contains(IdleNodeEmails.KeyOf(cmd.Node, cmd.Since, m.Key)));

    /// <summary>What came of one person's email: accepted or refused for good becomes history, never sent again; a transient failure records nothing, so it is tried again.</summary>
    public void RecordIdleNodeEmail(SendIdleNodeEmail cmd, string memberId, EmailDeliveryResult result, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(result, nameof(result));
        if (!Exists || !_members.ContainsKey(memberId) || _idleMailed.Contains(IdleNodeEmails.KeyOf(cmd.Node, cmd.Since, memberId))) return;
        var at = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        var since = cmd.Since.ToUniversalTime();
        // Who else still waits, so that whoever asked (the market's process manager) knows whether to ask again.
        var stillOwed = IdleOwed(cmd).Count(m => m.Key != memberId);
        if (result.Outcome == EmailDeliveryOutcome.Sent) RaiseEvent(new IdleNodeEmailedV1(cmd.Node, since, memberId, stillOwed, at, cmd.Metadata));
        else if (result.Outcome == EmailDeliveryOutcome.Rejected) RaiseEvent(new IdleNodeEmailRejectedV1(cmd.Node, since, memberId, stillOwed, $"HTTP {result.StatusCode}", at, cmd.Metadata));
    }

    /// <summary>What came of the email: accepted or refused for good becomes history, never sent again; a transient failure records nothing, so it is tried again.</summary>
    public void RecordInvitationEmail(SendInvitationEmail cmd, EmailDeliveryResult result, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(result, nameof(result));
        if (!Due(cmd, utcNow, out _)) return;
        var id = cmd.InvitationId.ToLowerInvariant();
        var at = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        if (result.Outcome == EmailDeliveryOutcome.Sent) RaiseEvent(new InvitationEmailedV1(id, at, cmd.Metadata));
        else if (result.Outcome == EmailDeliveryOutcome.Rejected) RaiseEvent(new InvitationEmailRejectedV1(id, $"HTTP {result.StatusCode}", at, cmd.Metadata));
    }

    private bool Due(SendInvitationEmail cmd, DateTime utcNow, out (string Email, DateTime ExpiresAt, string? InvitedByEmail, DateTime InvitedAt) invitation)
    {
        invitation = default;
        if (!Exists || _closed || _emailed.Contains(cmd.InvitationId ?? string.Empty)) return false;
        if (!_invitations.TryGetValue(cmd.InvitationId ?? string.Empty, out invitation)) return false;
        // Judged NOW, by the handler's clock: the command's stamp is when the process manager sent it, and a command that waited
        // in the queue (or was replayed) must not email an invitation that has expired since.
        return utcNow < invitation.ExpiresAt;
    }
}
