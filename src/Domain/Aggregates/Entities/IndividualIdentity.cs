namespace Domain.Aggregates.Entities;

public class IndividualIdentity
{
    public IndividualIdentity(string id, string license, DateTime applies)
    {
        Id = id;
        License = license;
        Applies = applies;
    }

    public string Id { get; }
    public string License { get; private set; }
    public string? StripeCustomerId { get; private set; }
    public bool SubscriptionCancelAtPeriodEnd { get; private set; }
    public bool PaymentFailed { get; private set; }
    public string? ApiKey { get; private set; }
    public DateTime Applies { get; private set; }

    public void SetLicense(string license) => License = license;
    public void SetStripeCustomerId(string stripeCustomerId) => StripeCustomerId = stripeCustomerId;
    public void SetSubscriptionCancelAtPeriodEnd(bool value) => SubscriptionCancelAtPeriodEnd = value;
    public void SetPaymentFailed(bool value) => PaymentFailed = value;
    public void SetApplies(DateTime applies) => Applies = applies;
    public void SetApiKey(string apiKey) => ApiKey = apiKey;
    /// <summary>No key, as at onboarding: the close takes it away.</summary>
    public void ClearApiKey() => ApiKey = null;

    // ── Model providers (2026-09-28): the account's own key per provider, encrypted; none = the Investor console is off for them ──
    private readonly Dictionary<string, ModelProviderKey> _modelProviderKeys = new(StringComparer.Ordinal);
    public IReadOnlyDictionary<string, ModelProviderKey> ModelProviderKeys => _modelProviderKeys;

    public void SetModelProviderKey(string provider, string keyCiphertext, string keyHint, DateTime applies)
    {
        _modelProviderKeys[provider] = new ModelProviderKey(keyCiphertext, keyHint, applies);
        Applies = applies;
    }

    public void ClearModelProviderKey(string provider, DateTime applies)
    {
        _modelProviderKeys.Remove(provider);
        Applies = applies;
    }
}

/// <summary>One provider's key as the account keeps it: the ciphertext (never a plaintext), the hint the page shows, and when it was set.</summary>
public sealed record ModelProviderKey(string Ciphertext, string Hint, DateTime SetAt);