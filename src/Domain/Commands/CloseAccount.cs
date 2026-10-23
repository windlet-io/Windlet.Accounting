using Evento;

namespace Domain.Commands;

/// <summary>
/// Closes the account for good: the key stops working and nothing of the person's is recorded after it — no key, no
/// message. Closing is a deliberate act, not a pause; there is no reopening. The stream stays, because the record of
/// what existed is not the same thing as the account.
/// </summary>
public class CloseAccount : Command
{
    public string TenantId { get; set; } = string.Empty;
    /// <summary>Optional, for the record: why it was closed (a test run's cleanup says so).</summary>
    public string? Reason { get; set; }
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
