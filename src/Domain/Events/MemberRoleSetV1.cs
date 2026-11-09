namespace Domain.Events;

/// <summary>The owner set a member's role; <see cref="PreviousRoleId"/> is the one they held until now.</summary>
public class MemberRoleSetV1 : Evento.Event
{
    public MemberRoleSetV1(string memberId, string roleId, string previousRoleId, string setBy, DateTime setAt, IDictionary<string, string> metadata)
    {
        MemberId = memberId;
        RoleId = roleId;
        PreviousRoleId = previousRoleId;
        SetBy = setBy;
        SetAt = setAt;
        Metadata = metadata;
    }

    public string MemberId { get; }
    public string RoleId { get; }
    public string PreviousRoleId { get; }
    public string SetBy { get; }
    public DateTime SetAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
