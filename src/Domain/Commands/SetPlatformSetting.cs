using Evento;

namespace Domain.Commands;

/// <summary>
/// A platform setting set to a value, by an administrator (behavioralstate/spec#148). CorrelationId is the platform's id (the
/// ConfiguringPlatform stream); Name is a setting of the edge's catalogue and Value its canonical text, checked against the
/// catalogue's type and bounds before the command is queued. Who set it is the command's sender, in its metadata (spec#149).
/// </summary>
public class SetPlatformSetting : Command
{
    public string CorrelationId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
