using Evento;

namespace Domain.Commands;

public class RecordObjectStored : Command
{
    public string TenantId { get; set; } = string.Empty;
    public string Key { get; set; } = string.Empty;
    public long Bytes { get; set; }
    public string Upload { get; set; } = string.Empty;
    public int? KeepDays { get; set; }
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
