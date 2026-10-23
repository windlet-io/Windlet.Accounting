namespace Domain.Aggregates.Entities;

/// <summary>The account as its stream rebuilds it: its id, the email it was opened with, at most one API key, and the instant of its last change.</summary>
public class IndividualIdentity
{
    public IndividualIdentity(string id, string? email, DateTime applies)
    {
        Id = id;
        Email = email;
        Applies = applies;
    }

    public string Id { get; }
    public string? Email { get; }
    public string? ApiKey { get; private set; }
    /// <summary>When the account last changed: a command stamped at or before it is a redelivery or an out-of-order replay.</summary>
    public DateTime Applies { get; private set; }

    public void SetApplies(DateTime applies) => Applies = applies;
    public void SetApiKey(string apiKey) => ApiKey = apiKey;
    /// <summary>No key, as at onboarding: the close takes it away.</summary>
    public void ClearApiKey() => ApiKey = null;
}
