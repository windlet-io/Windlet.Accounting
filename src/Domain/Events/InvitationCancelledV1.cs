namespace Domain.Events;

/// <summary>A member withdrew an invitation that was still waiting.</summary>
public class InvitationCancelledV1 : Evento.Event
{
    public InvitationCancelledV1(string invitationId, string cancelledBy, DateTime cancelledAt, IDictionary<string, string> metadata)
    {
        InvitationId = invitationId;
        CancelledBy = cancelledBy;
        CancelledAt = cancelledAt;
        Metadata = metadata;
    }

    public string InvitationId { get; }
    public string CancelledBy { get; }
    public DateTime CancelledAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
