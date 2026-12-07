using Evento;

namespace Domain.Commands;

/// <summary>
/// The market's process manager asks for the email that tells an account's people a node of theirs sits idle (Windlet.Ui#204): only the
/// platform's credential sends it, on the account's route, once for each idle stretch the market told.
/// </summary>
public class SendIdleNodeEmail : Command
{
    public string TenantId { get; set; } = string.Empty;
    public string Node { get; set; } = string.Empty;
    public DateTime Since { get; set; }
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
