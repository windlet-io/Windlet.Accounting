using Domain.Aggregates.ValueObjects;

namespace Domain.Aggregates.Entities;

/// <summary>Which kind of identity holds the account: a person, or an organisation that is a tenant of its own.</summary>
public enum AccountKind
{
    Individual,
    Organisation
}

/// <summary>
/// The account as its stream rebuilds it: its id and kind, the email a person's was opened with, at most one API key, the
/// billing identity when one is set, and the instant of its last change.
/// </summary>
public class AccountIdentity
{
    public AccountIdentity(string id, AccountKind kind, string? email, DateTime applies)
    {
        Id = id;
        Kind = kind;
        Email = email;
        Applies = applies;
    }

    public string Id { get; }
    public AccountKind Kind { get; }
    /// <summary>The person's email, from their sign-in; an organisation has none of its own (its invoice has one, on the billing identity).</summary>
    public string? Email { get; }
    public string? ApiKey { get; private set; }
    public BillingIdentity? BillingIdentity { get; private set; }
    /// <summary>When the account last changed: a command stamped at or before it is a redelivery or an out-of-order replay.</summary>
    public DateTime Applies { get; private set; }

    /// <summary>Moves the instant of the last change forward, never back: a claim stamped before it records its key and leaves it.</summary>
    public void SetApplies(DateTime applies)
    {
        if (applies > Applies) Applies = applies;
    }
    public void SetApiKey(string apiKey) => ApiKey = apiKey;
    /// <summary>No key, as at onboarding: the close takes it away.</summary>
    public void ClearApiKey() => ApiKey = null;
    public void SetBillingIdentity(BillingIdentity identity, DateTime applies)
    {
        BillingIdentity = identity;
        Applies = applies;
    }
}
