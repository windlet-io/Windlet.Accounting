namespace Domain.Events;

/// <summary>The invited person accepted and is a member, in the role they were invited with.</summary>
public class MemberJoinedV1 : Evento.Event
{
    public MemberJoinedV1(string invitationId, string memberId, string email, string role, DateTime joinedAt, IDictionary<string, string> metadata)
    {
        InvitationId = invitationId;
        MemberId = memberId;
        Email = email;
        Role = role;
        JoinedAt = joinedAt;
        Metadata = metadata;
    }

    public string InvitationId { get; }
    public string MemberId { get; }
    public string Email { get; }
    public string Role { get; }
    public DateTime JoinedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
