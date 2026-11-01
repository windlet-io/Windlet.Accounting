namespace Domain.Commands;

/// <summary>
/// What every workspace command carries (behavioralstate/spec#200): the workspace it is about by CorrelationId (the Collaborating
/// stream key) and the metadata the mapper stamps; TenantId is the account whose route it came in on. Who acted (OwnerEmail,
/// InvitedBy, MemberId, RemovedBy, ...) is written by the edge from the caller's credential, never taken from the payload: the
/// aggregate decides on it, so it must be the caller's.
/// </summary>
public interface IWorkspaceCommand
{
    string CorrelationId { get; }
    IDictionary<string, string> Metadata { get; set; }
}
