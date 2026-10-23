using Evento;

namespace Domain.Commands;

/// <summary>The administrator's key stops opening anything. CorrelationId is the administrator's id.</summary>
public class RevokeAdminKey : Command
{
    public string CorrelationId { get; set; } = string.Empty;
    public string AdminId { get; set; } = string.Empty;
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
