using Evento;

namespace Domain.Commands;

public class RecordOutputFailure : Command
{
    public string TenantId { get; set; } = string.Empty;
    public string Order { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
