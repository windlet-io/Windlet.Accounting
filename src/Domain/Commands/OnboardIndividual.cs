using Evento;

namespace Domain.Commands;

/// <summary>Opens a person's account on their first sign-in: sent by the platform for the person. UserId is the sign-in's subject and the account id.</summary>
public class OnboardIndividual : Command
{
    public string UserId { get; set; } = string.Empty;
    public string? Email { get; set; }
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
