namespace Domain.Events;

/// <summary>A member invited a person by email; the invitation waits until <see cref="ExpiresAt"/>. <see cref="Role"/> is the role they join with,
/// always <c>member</c> until the roles come (Windlet.Ui#93 decision 9).</summary>
public class MemberInvitedV1 : Evento.Event
{
    public MemberInvitedV1(string invitationId, string email, string workspaceName, string invitedBy, string? invitedByEmail, string role, DateTime invitedAt, DateTime expiresAt, IDictionary<string, string> metadata)
    {
        InvitationId = invitationId;
        Email = email;
        WorkspaceName = workspaceName;
        InvitedBy = invitedBy;
        InvitedByEmail = invitedByEmail;
        Role = role;
        InvitedAt = invitedAt;
        ExpiresAt = expiresAt;
        Metadata = metadata;
    }

    public string InvitationId { get; }
    /// <summary>Lowercased: an invitation is matched to the account whose email it names, whatever the casing.</summary>
    public string Email { get; }
    public string WorkspaceName { get; }
    public string InvitedBy { get; }
    public string? InvitedByEmail { get; }
    public string Role { get; }
    public DateTime InvitedAt { get; }
    public DateTime ExpiresAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
