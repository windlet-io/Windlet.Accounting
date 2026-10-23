using Evento;

namespace Domain.Commands;

/// <summary>The token endpoint exchanged the approved request for a key: the hash lands on the administrator, the request is claimed.</summary>
public class ClaimAdminRegistration : Command
{
    public string CorrelationId { get; set; } = string.Empty;
    public string AdminId { get; set; } = string.Empty;
    /// <summary>The approver's email as the approval recorded it (the token endpoint reads it from the registration): kept beside the key, for the admin site's list.</summary>
    public string? AdminEmail { get; set; }
    public string KeyHash { get; set; } = string.Empty;
    public string KeyLabel { get; set; } = string.Empty;
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
