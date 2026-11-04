using Evento;

namespace Domain.Commands;

/// <summary>
/// What an order cost an account (behavioralstate/spec#203), sent by the funding process manager through the edge once the order ended. The same
/// Ref again counts once.
/// </summary>
public class DrawCash : Command
{
    public string TenantId { get; set; } = string.Empty;
    public string Ref { get; set; } = string.Empty;
    public string Kind { get; set; } = string.Empty;
    public long Amount { get; set; }
    public string Currency { get; set; } = string.Empty;
    public DateTime At { get; set; }
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
