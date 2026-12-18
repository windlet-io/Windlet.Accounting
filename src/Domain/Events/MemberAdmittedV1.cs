namespace Domain.Events;

/// <summary>Someone of the workspace's directory signed in and is a member, with no invitation.</summary>
public class MemberAdmittedV1 : Evento.Event
{
    public MemberAdmittedV1(string memberId, string email, string role, DateTime admittedAt, IDictionary<string, string> metadata)
    {
        MemberId = memberId;
        Email = email;
        Role = role;
        AdmittedAt = admittedAt;
        Metadata = metadata;
    }

    public string MemberId { get; }
    public string Email { get; }
    public string Role { get; }
    public DateTime AdmittedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
