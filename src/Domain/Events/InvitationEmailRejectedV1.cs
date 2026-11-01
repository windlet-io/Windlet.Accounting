namespace Domain.Events;

/// <summary>The mail provider refused the invitation's email for good (an address it cannot deliver to): it is not sent again.</summary>
public class InvitationEmailRejectedV1 : Evento.Event
{
    public InvitationEmailRejectedV1(string invitationId, string reason, DateTime rejectedAt, IDictionary<string, string> metadata)
    {
        InvitationId = invitationId;
        Reason = reason;
        RejectedAt = rejectedAt;
        Metadata = metadata;
    }

    public string InvitationId { get; }
    /// <summary>The provider's status only ("HTTP 400"): never its text, which may quote the address.</summary>
    public string Reason { get; }
    public DateTime RejectedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
