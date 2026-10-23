using Domain.Aggregates.Entities;
using Domain.Commands;
using Domain.Events;
using Domain.Services;
using Evento;
using System.Globalization;

namespace Domain.Aggregates;

public class ManagingIndividual : AggregateBase
{
    public override string AggregateId => _individualIdentity?.Id ?? string.Empty;
    private IndividualIdentity? _individualIdentity;
    private string _email = string.Empty;
    private DateTime? _lastFeedbackApplies;
    private DateTime? _lastSupportReplyApplies;
    private bool _isClosed;
    private const int FeedbackMaxLength = 4000;
    private const int CloseReasonMaxLength = 200;

    public ManagingIndividual()
    {
        RegisterTransition<IndividualOnboardedV1>(Apply);
        RegisterTransition<IndividualConfiguredV1>(Apply);
        RegisterTransition<LicenseRenewedV1>(Apply);
        RegisterTransition<SubscriptionStatusUpdatedV1>(Apply);
        RegisterTransition<PaymentStatusUpdatedV1>(Apply);
        RegisterTransition<PaidPlanCancelledV1>(Apply);
        RegisterTransition<ApiKeyGeneratedV1>(Apply);
        RegisterTransition<LicenseOverriddenV1>(Apply);
        RegisterTransition<FeedbackSubmittedV1>(Apply);
        RegisterTransition<SupportReplyPostedV1>(Apply);
        RegisterTransition<SupportReplyPostedV2>(Apply);
        RegisterTransition<ModelProviderKeySetV1>(Apply);
        RegisterTransition<ModelProviderKeyClearedV1>(Apply);
        RegisterTransition<AccountClosedV1>(Apply);
    }

    // The identity's Applies is what IsOldCommand compares a command's `$applies` against, parsed the same way it parses it
    // (DateTime.TryParse, like Apply(ApiKeyGeneratedV1)) — the event's own UTC instant would be off by the host's offset.
    private void Apply(ModelProviderKeySetV1 evt) => _individualIdentity?.SetModelProviderKey(evt.Provider, evt.KeyCiphertext, evt.KeyHint, GuardApplies(evt.Metadata) ?? evt.SetAt);
    private void Apply(ModelProviderKeyClearedV1 evt) => _individualIdentity?.ClearModelProviderKey(evt.Provider, GuardApplies(evt.Metadata) ?? evt.ClearedAt);

    // Closed is for good: the key goes with it, and nothing of the person's is recorded after it (no key, no message).
    private void Apply(AccountClosedV1 evt)
    {
        _individualIdentity?.ClearApiKey();
        _isClosed = true;
    }

    private static DateTime? GuardApplies(IDictionary<string, string> metadata)
        => metadata.TryGetValue("$applies", out var s) && DateTime.TryParse(s, out var applies) ? applies : null;

    private void Apply(IndividualOnboardedV1 evt)
    {
        _individualIdentity = new IndividualIdentity(evt.Metadata["$correlationId"], evt.License, evt.BillingStart);
        _email = evt.Email ?? string.Empty;
    }

    private void Apply(FeedbackSubmittedV1 evt)
    {
        // Feedback is append-only; the only state it carries is its $applies,
        // used to reject replayed/out-of-order SubmitFeedback commands.
        _lastFeedbackApplies = AppliesOf(evt.Metadata) ?? _lastFeedbackApplies;
    }

    private void Apply(SupportReplyPostedV1 evt)
    {
        // Same shape as feedback: append-only, the only state kept is $applies for the replay guard.
        _lastSupportReplyApplies = AppliesOf(evt.Metadata) ?? _lastSupportReplyApplies;
    }

    private void Apply(SupportReplyPostedV2 evt)
    {
        // The administrator's answer and the platform's are ONE reply timeline: the same guard.
        _lastSupportReplyApplies = AppliesOf(evt.Metadata) ?? _lastSupportReplyApplies;
    }

    private void Apply(IndividualConfiguredV1 evt)
    {
        if (_individualIdentity == null) return;
        _individualIdentity.SetLicense(evt.License);
        _individualIdentity.SetStripeCustomerId(evt.StripeCustomerId);
    }

    private void Apply(LicenseRenewedV1 evt)
    {
        _individualIdentity?.SetLicense(evt.License);
    }

    private void Apply(SubscriptionStatusUpdatedV1 evt)
    {
        _individualIdentity?.SetSubscriptionCancelAtPeriodEnd(evt.SubscriptionCancelAtPeriodEnd);
    }

    private void Apply(PaymentStatusUpdatedV1 evt)
    {
        _individualIdentity?.SetPaymentFailed(evt.PaymentFailed);
    }

    private void Apply(PaidPlanCancelledV1 evt)
    {
        if (_individualIdentity == null) return;
        _individualIdentity.SetLicense(evt.License);
        _individualIdentity.SetSubscriptionCancelAtPeriodEnd(false);
        _individualIdentity.SetPaymentFailed(false);
    }

    private void Apply(LicenseOverriddenV1 evt)
    {
        if (_individualIdentity == null) return;
        _individualIdentity.SetLicense(evt.License);
        _individualIdentity.SetSubscriptionCancelAtPeriodEnd(false);
        _individualIdentity.SetPaymentFailed(false);
    }

    private void Apply(ApiKeyGeneratedV1 evt)
    {
        if (_individualIdentity == null) return;
        if (evt.Metadata.TryGetValue("$applies", out var appliesStr) &&
            DateTime.TryParse(appliesStr, out var applies))
            _individualIdentity.SetApplies(applies);
        _individualIdentity.SetApiKey(evt.Hash);
    }

    public static ManagingIndividual Create()
    {
        return new ManagingIndividual();
    }

    public void OnboardIndividual(OnboardIndividual cmd)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        Ensure.NotNull(cmd.Metadata["$correlationId"], "$correlationId");
        Ensure.NotNullOrWhiteSpace(cmd.License, nameof(cmd.License));
        Ensure.NotNullOrEmpty(cmd.UserId, nameof(cmd.UserId));

        if (_individualIdentity != null)
            return;

        var applies = DateTime.UtcNow;
        if (cmd.Metadata.TryGetValue("$applies", out var appliesStr) &&
            DateTime.TryParse(appliesStr, out var appliesParsed))
        {
            applies = appliesParsed;
        }

        var (expiration, terms) = LicenseTermsFactory.CreateWithInterval(cmd.Metadata["$correlationId"], cmd.License, applies);
        RaiseEvent(new IndividualOnboardedV1(cmd.Email, cmd.License, expiration, terms.Price, terms.Currency, terms.BillingInterval, terms.Features, applies, cmd.Metadata));
    }

    public void ConfigureIndividual(ConfigureIndividual cmd)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        Ensure.NotNullOrWhiteSpace(cmd.License, nameof(cmd.License));
        Ensure.NotNullOrEmpty(cmd.UserId, nameof(cmd.UserId));

        if (_individualIdentity == null)
            return;

        // Check if the license is changing, and only raise event if it is different
        if (_individualIdentity.License == cmd.License) 
            return;

        var applies = DateTime.UtcNow;
        if (cmd.Metadata.TryGetValue("$applies", out var appliesStr) &&
            DateTime.TryParse(appliesStr, out var appliesParsed))
        {
            applies = appliesParsed;
        }
        var (expiration, terms) = LicenseTermsFactory.CreateWithInterval(cmd.Metadata["$correlationId"], cmd.License, applies, cmd.BillingInterval);
        RaiseEvent(new IndividualConfiguredV1(cmd.License, expiration, terms.Price, terms.Currency, terms.BillingInterval, terms.Features, applies, cmd.StripeCustomerId, cmd.Metadata));
    }

    public void RenewLicense(RenewLicense cmd)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        Ensure.NotNullOrWhiteSpace(cmd.License, nameof(cmd.License));
        Ensure.NotNullOrEmpty(cmd.UserId, nameof(cmd.UserId));

        if (_individualIdentity == null)
            return;

        var applies = DateTime.UtcNow;
        if (cmd.Metadata.TryGetValue("$applies", out var appliesStr) &&
            DateTime.TryParse(appliesStr, out var appliesParsed))
        {
            applies = appliesParsed;
        }

        var (expiration, terms) = LicenseTermsFactory.CreateWithInterval(cmd.Metadata["$correlationId"], cmd.License, applies, cmd.BillingInterval);
        var price = cmd.PricePaid ?? terms.Price;
        RaiseEvent(new LicenseRenewedV1(cmd.License, expiration, price, terms.Currency, terms.BillingInterval, applies, cmd.Metadata));
    }

    public void UpdateSubscriptionStatus(UpdateSubscriptionStatus cmd)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        Ensure.NotNullOrEmpty(cmd.UserId, nameof(cmd.UserId));

        if (_individualIdentity == null)
            return;

        RaiseEvent(new SubscriptionStatusUpdatedV1(cmd.SubscriptionCancelAtPeriodEnd, cmd.Metadata));
    }

    public void CancelPaidPlan(CancelPaidPlan cmd)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        Ensure.NotNullOrEmpty(cmd.UserId, nameof(cmd.UserId));

        if (_individualIdentity == null)
            return;

        if (_individualIdentity.License == "FreeTrial")
            return;

        RaiseEvent(new PaidPlanCancelledV1("FreeTrial", cmd.Reason, cmd.Metadata));
    }

    public void OverrideLicense(OverrideLicense cmd)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        Ensure.NotNullOrEmpty(cmd.UserId, nameof(cmd.UserId));
        Ensure.NotNullOrWhiteSpace(cmd.LicenseId, nameof(cmd.LicenseId));
        Ensure.NotNullOrWhiteSpace(cmd.BillingInterval, nameof(cmd.BillingInterval));
        if (cmd.Price > 0)
            Ensure.NotNullOrWhiteSpace(cmd.Currency, nameof(cmd.Currency));

        if (_individualIdentity == null)
            return;

        if (IsOldCommand(cmd))
            return;

        var allTerms = LicenseTermsFactory.Create(cmd.Metadata["$correlationId"]);
        var terms = allTerms.FirstOrDefault(t => string.Equals(t.Name, cmd.LicenseId, StringComparison.OrdinalIgnoreCase))
            ?? throw new ArgumentException($"Unknown license type: {cmd.LicenseId}");
        RaiseEvent(new LicenseOverriddenV1(cmd.LicenseId, terms.Name, cmd.ExpiryDate, cmd.Price, cmd.Currency,
            cmd.BillingInterval, cmd.Metadata));
    }

    public void UpdatePaymentStatus(UpdatePaymentStatus cmd)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        Ensure.NotNullOrEmpty(cmd.UserId, nameof(cmd.UserId));

        if (_individualIdentity == null)
            return;

        RaiseEvent(new PaymentStatusUpdatedV1(cmd.PaymentFailed, cmd.Metadata));
    }

    public void SubmitFeedback(SubmitFeedback cmd)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        Ensure.NotNullOrEmpty(cmd.FeedbackId, nameof(cmd.FeedbackId));
        Ensure.NotNullOrEmpty(cmd.TenantId, nameof(cmd.TenantId));

        if (_individualIdentity == null || _isClosed)
            return;

        // Reject replayed/out-of-order commands: anything not strictly newer than the last feedback
        var applies = AppliesOf(cmd.Metadata);
        if (applies != null && _lastFeedbackApplies != null && applies <= _lastFeedbackApplies)
            return;

        var message = cmd.Message?.Trim();
        if (string.IsNullOrWhiteSpace(message) || message.Length > FeedbackMaxLength)
            return;

        RaiseEvent(new FeedbackSubmittedV1(cmd.FeedbackId, message, cmd.Page ?? string.Empty, _email, cmd.Metadata));
    }

    public void PostSupportReply(PostSupportReply cmd)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        Ensure.NotNullOrEmpty(cmd.ReplyId, nameof(cmd.ReplyId));
        Ensure.NotNullOrEmpty(cmd.TenantId, nameof(cmd.TenantId));

        // A reply is addressed to an individual — no individual, nothing to reply to; a closed one is not written to.
        if (_individualIdentity == null || _isClosed)
            return;

        // Reject replayed/out-of-order commands: anything not strictly newer than the last reply.
        // Guarded independently of feedback so a user message and our reply can never starve
        // each other (they interleave in one thread but are two separate command timelines).
        var applies = AppliesOf(cmd.Metadata);
        if (applies != null && _lastSupportReplyApplies != null && applies <= _lastSupportReplyApplies)
            return;

        var message = cmd.Message?.Trim();
        if (string.IsNullOrWhiteSpace(message) || message.Length > FeedbackMaxLength)
            return;

        RaiseEvent(new SupportReplyPostedV1(cmd.ReplyId, message, cmd.AuthorEmail ?? string.Empty, _email, cmd.Metadata));
    }

    /// <summary>
    /// An administrator's own answer: the same thread and the same reply guard as PostSupportReply, the record naming who
    /// answered. The edge binds AuthorId/AuthorEmail to the administrator's session or their agent's key; an answer that
    /// names nobody is nobody's and is not recorded. Raises V2 beside V1 — V1 is the platform credential's and stays as it is.
    /// </summary>
    public void SubmitSupportReply(SubmitSupportReply cmd)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        Ensure.NotNullOrEmpty(cmd.ReplyId, nameof(cmd.ReplyId));
        Ensure.NotNullOrEmpty(cmd.TenantId, nameof(cmd.TenantId));

        if (_individualIdentity == null || _isClosed)
            return;

        if (string.IsNullOrWhiteSpace(cmd.AuthorId))
            return;

        var applies = AppliesOf(cmd.Metadata);
        if (applies != null && _lastSupportReplyApplies != null && applies <= _lastSupportReplyApplies)
            return;

        var message = cmd.Message?.Trim();
        if (string.IsNullOrWhiteSpace(message) || message.Length > FeedbackMaxLength)
            return;

        RaiseEvent(new SupportReplyPostedV2(cmd.ReplyId, message, cmd.AuthorId.Trim(), InputText.Sanitise(cmd.AuthorEmail, 256) ?? string.Empty, _email, cmd.Metadata));
    }

    private static DateTime? AppliesOf(IDictionary<string, string> metadata)
        => metadata.TryGetValue("$applies", out var s)
           && DateTime.TryParse(s, CultureInfo.InvariantCulture,
               DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var dt)
            ? dt
            : null;

    public void GenerateApiKey(GenerateApiKey cmd)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        Ensure.NotNullOrWhiteSpace(cmd.TenantId, nameof(cmd.TenantId));
        Ensure.NotNullOrWhiteSpace(cmd.Hash, nameof(cmd.Hash));

        if (_individualIdentity == null || _isClosed)
            return;

        if (IsOldCommand(cmd)) 
            return;

        RaiseEvent(new ApiKeyGeneratedV1(cmd.Hash, cmd.Metadata));
    }

    /// <summary>
    /// Closes the account for good. The key goes with it, so the agent holding it stops working as soon as the projection
    /// lands — a closed account must not keep acting. Closing twice raises nothing; there is no reopening, and a command
    /// for an account that was never onboarded is a no-op like every other. No key comes after it either: neither
    /// <see cref="GenerateApiKey"/> nor <see cref="RecordRegistrationKey"/> records one for a closed account (an agent's
    /// registration still completes, with nothing to redeem), and no message lands on it.
    /// </summary>
    public void CloseAccount(CloseAccount cmd)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        Ensure.NotNullOrWhiteSpace(cmd.TenantId, nameof(cmd.TenantId));

        if (_individualIdentity == null || _isClosed)
            return;

        var at = CommandTime.AppliesOf(cmd.Metadata) ?? DateTime.UtcNow;
        RaiseEvent(new AccountClosedV1(InputText.Sanitise(cmd.Reason, CloseReasonMaxLength), at, cmd.Metadata));
    }

    /// <summary>
    /// The key an agent claimed through an approved registration (called by Registering.Claim): records the
    /// hash on THIS account exactly like GenerateApiKey does, labelled with the agent. Idempotent on the hash —
    /// a redelivered claim after a crash between the two saves raises nothing here and lets the registration
    /// step complete. The metadata is rebuilt for the account stream ($correlationId and tenant-id = this
    /// tenant): the claim command's own metadata is keyed on the REGISTRATION id, which the Alerts projection
    /// must never see as a tenant. No account, or a closed one → silent no-op.
    /// </summary>
    public void RecordRegistrationKey(string keyHash, string keyLabel, IDictionary<string, string> claimMetadata, DateTime utcNow)
    {
        Ensure.NotNull(claimMetadata, nameof(claimMetadata));
        if (_individualIdentity == null || _isClosed) return;
        if (!CommandTime.IsSha256Hex(keyHash)) return;
        if (string.Equals(_individualIdentity.ApiKey, keyHash, StringComparison.Ordinal)) return;
        var at = CommandTime.AppliesOf(claimMetadata) ?? utcNow;
        var metadata = new Dictionary<string, string>(claimMetadata)
        {
            ["$correlationId"] = _individualIdentity.Id,
            ["tenant-id"] = _individualIdentity.Id,
            ["$applies"] = at.ToString("O")
        };
        RaiseEvent(new ApiKeyGeneratedV1(keyHash, metadata, InputText.Sanitise(keyLabel, Registering.AgentLabelMaxLength) ?? string.Empty));
    }

    /// <summary>
    /// The person's own key for a model provider (2026-09-28), kept ENCRYPTED like a broker's credential: the event carries the
    /// ciphertext and the last four characters, never the key. A malformed provider or key raises nothing (the edge's schema
    /// says why in words); a second key for the same provider supersedes. Guarded by `$applies` like every account change.
    /// </summary>
    public void SetModelProviderKey(SetModelProviderKey cmd, IEncryptionService encryption)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        Ensure.NotNull(encryption, nameof(encryption));
        Ensure.NotNullOrWhiteSpace(cmd.TenantId, nameof(cmd.TenantId));

        if (_individualIdentity == null || _isClosed)
            return;
        var provider = ModelProviders.ValidProvider(cmd.Provider);
        var key = ModelProviders.ValidKey(cmd.ApiKey);
        if (provider is null || key is null)
            return;
        if (IsOldCommand(cmd))
            return;

        var applies = CommandTime.AppliesOf(cmd.Metadata) ?? DateTime.UtcNow;
        RaiseEvent(new ModelProviderKeySetV1(provider, encryption.Encrypt(key), ModelProviders.HintOf(key), applies, cmd.Metadata));
    }

    /// <summary>No key for that provider = no-op (a second clear, or one that was never set).</summary>
    public void ClearModelProviderKey(ClearModelProviderKey cmd)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        Ensure.NotNullOrWhiteSpace(cmd.TenantId, nameof(cmd.TenantId));

        if (_individualIdentity == null)
            return;
        var provider = ModelProviders.ValidProvider(cmd.Provider);
        if (provider is null || !_individualIdentity.ModelProviderKeys.ContainsKey(provider))
            return;
        if (IsOldCommand(cmd))
            return;

        var applies = CommandTime.AppliesOf(cmd.Metadata) ?? DateTime.UtcNow;
        RaiseEvent(new ModelProviderKeyClearedV1(provider, applies, cmd.Metadata));
    }

    private bool IsOldCommand(Command cmd)
    {
        if (_individualIdentity == null)
            return false;
        var applies = DateTime.UtcNow;
        if (cmd.Metadata.TryGetValue("$applies", out var appliesStr) &&
            DateTime.TryParse(appliesStr, out var appliesParsed))
            applies = appliesParsed;
        return applies <= _individualIdentity.Applies;
    }
}