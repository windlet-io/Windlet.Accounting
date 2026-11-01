using Evento;

namespace Domain.Commands;

/// <summary>
/// Cash an administrator gives an account (behavioralstate/spec#203): for a test, compensation or beta credit, never refunded.
/// TenantId is the account; GrantId is the grant's own id, the same one twice counting once; Amount is in whole millionths of the
/// menu's currency. Who granted it is the command's sender, in its metadata (spec#149).
/// </summary>
public class GrantCash : Command
{
    public string TenantId { get; set; } = string.Empty;
    public string GrantId { get; set; } = string.Empty;
    public long Amount { get; set; }
    public string Reason { get; set; } = string.Empty;
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
