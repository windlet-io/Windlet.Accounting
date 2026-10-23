namespace Domain.Events;

/// <summary>
/// A person's account is opened, keyed by their sign-in's subject (the Hanko user id, the stream's $correlationId): the email
/// their sign-in verified when it could be read, and when. Nothing of a plan rides on it: Windlet bills by usage, from the
/// market's events, never by licence.
/// </summary>
public class IndividualOnboardedV1 : Evento.Event
{
    public IndividualOnboardedV1(string email, DateTime onboardedAt, IDictionary<string, string> metadata)
    {
        Email = email;
        OnboardedAt = onboardedAt;
        Metadata = metadata;
    }

    public string Email { get; }
    public DateTime OnboardedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
