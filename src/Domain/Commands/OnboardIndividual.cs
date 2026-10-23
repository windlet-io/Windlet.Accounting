using Evento;

namespace Domain.Commands;

public class OnboardIndividual : Command
{
    public string UserId { get; set; }
    public string Email { get; set; }
    public string License { get; set; }
    public IDictionary<string, string> Metadata { get; set; }
}