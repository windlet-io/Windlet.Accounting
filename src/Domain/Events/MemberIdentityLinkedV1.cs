namespace Domain.Events;

/// <summary>This person of the workspace signs in as this identity of its directory: Subject is the provider's own id of the person, never an email. A later one for the same person supersedes it.</summary>
public class MemberIdentityLinkedV1 : Evento.Event
{
    public MemberIdentityLinkedV1(string memberId, string provider, string directory, string subject, DateTime linkedAt, IDictionary<string, string> metadata)
    {
        MemberId = memberId;
        Provider = provider;
        Directory = directory;
        Subject = subject;
        LinkedAt = linkedAt;
        Metadata = metadata;
    }

    public string MemberId { get; }
    public string Provider { get; }
    public string Directory { get; }
    public string Subject { get; }
    public DateTime LinkedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
