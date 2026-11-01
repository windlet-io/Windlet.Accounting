namespace Domain.Events;

/// <summary>The mail provider accepted the invitation's email for delivery.</summary>
public class InvitationEmailedV1 : Evento.Event
{
    public InvitationEmailedV1(string invitationId, DateTime emailedAt, IDictionary<string, string> metadata)
    {
        InvitationId = invitationId;
        EmailedAt = emailedAt;
        Metadata = metadata;
    }

    public string InvitationId { get; }
    public DateTime EmailedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
