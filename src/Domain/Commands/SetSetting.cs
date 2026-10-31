using Evento;

namespace Domain.Commands;

/// <summary>
/// One of the account's own settings set to a value, by its person or its agent on its own lane (behavioralstate/spec#148
/// decision 9). Name is a tenant setting of the edge's catalogue and Value its canonical text, checked against the catalogue
/// before the command is queued. Who set it is the command's sender, in its metadata (spec#149).
/// </summary>
public class SetSetting : Command
{
    public string TenantId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
