namespace Domain.Events;

/// <summary>The invited person said no.</summary>
public class InvitationDeclinedV1 : Evento.Event
{
    public InvitationDeclinedV1(string invitationId, DateTime declinedAt, IDictionary<string, string> metadata)
    {
        InvitationId = invitationId;
        DeclinedAt = declinedAt;
        Metadata = metadata;
    }

    public string InvitationId { get; }
    public DateTime DeclinedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
