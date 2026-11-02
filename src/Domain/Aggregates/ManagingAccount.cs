using Domain.Aggregates.Entities;
using Domain.Aggregates.ValueObjects;
using Domain.Commands;
using Domain.Events;
using Domain.Services;
using Evento;

namespace Domain.Aggregates;

/// <summary>
/// The account (tenant) of either kind of identity (behavioralstate/spec#123, decisions 1 and 5): a person's, keyed by their
/// sign-in's subject, or a workspace's, keyed by the id the platform minted. Onboarded once, holding the legal entity its
/// invoices name, at most ONE API key (a person's: a workspace takes none here), its support thread, and closed for good. Every guard is a
/// silent no-op: the edge refuses in words first, and what reaches here that cannot apply is not domain history.
/// </summary>
public class ManagingAccount : AggregateBase
{
    public override string AggregateId => _identity?.Id ?? string.Empty;
    private AccountIdentity? _identity;
    private string _email = string.Empty;
    private DateTime? _lastFeedbackApplies;
    private DateTime? _lastSupportReplyApplies;
    private bool _isClosed;
    /// <summary>Every key hash the account has held: a claim redelivered for one of them is the same claim again, whatever came since.</summary>
    private readonly HashSet<string> _keysHeld = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (long Bytes, string Upload)> _objects = new(StringComparer.Ordinal);
    private readonly HashSet<string> _uploads = new(StringComparer.Ordinal);
    private readonly HashSet<string> _failedOutputs = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (string Value, DateTime SetAt)> _settings = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (bool Held, DateTime At)> _modelKeys = new(StringComparer.Ordinal);
    public long StoredBytes => _objects.Values.Sum(o => o.Bytes);
    public const int KeyMaxLength = 256;
    private const int SettingValueMaxLength = 256;
    private const int FeedbackMaxLength = 4000;
    private const int CloseReasonMaxLength = 200;

    public ManagingAccount()
    {
        RegisterTransition<IndividualOnboardedV1>(Apply);
        RegisterTransition<WorkspaceOnboardedV1>(Apply);
        RegisterTransition<BillingIdentitySetV1>(Apply);
        RegisterTransition<ApiKeyGeneratedV1>(Apply);
        RegisterTransition<ApiKeyRevokedV1>(Apply);
        RegisterTransition<FeedbackSubmittedV1>(Apply);
        RegisterTransition<SupportReplyPostedV1>(Apply);
        RegisterTransition<SupportReplyPostedV2>(Apply);
        RegisterTransition<AccountClosedV1>(Apply);
        RegisterTransition<ObjectStoredV1>(Apply);
        RegisterTransition<ObjectDeletedV1>(Apply);
        RegisterTransition<OutputFailureRecordedV1>(evt => _failedOutputs.Add(evt.Order));
        RegisterTransition<TenantSettingSetV1>(evt => _settings[evt.Name] = (evt.Value, evt.SetAt));
        RegisterTransition<ModelProviderKeySetV1>(evt => _modelKeys[evt.Provider] = (true, evt.SetAt));
        RegisterTransition<ModelProviderKeyClearedV1>(evt => _modelKeys[evt.Provider] = (false, evt.ClearedAt));
    }

    public static ManagingAccount Create() => new();

    private void Apply(IndividualOnboardedV1 evt)
    {
        _identity = new AccountIdentity(evt.Metadata["$correlationId"], AccountKind.Individual, evt.Email, evt.OnboardedAt);
        _email = evt.Email ?? string.Empty;
    }

    private void Apply(WorkspaceOnboardedV1 evt) =>
        _identity = new AccountIdentity(evt.Metadata["$correlationId"], AccountKind.Workspace, null, evt.CreatedAt);

    private void Apply(BillingIdentitySetV1 evt) =>
        _identity?.SetBillingIdentity(new BillingIdentity(evt.LegalName, evt.RegistrationNumber, evt.AddressLines, evt.Country, evt.BillingEmail), evt.SetAt);

    private void Apply(ApiKeyGeneratedV1 evt)
    {
        if (_identity == null) return;
        if (CommandTime.AppliesOf(evt.Metadata) is { } applies)
            _identity.SetApplies(applies);
        _identity.SetApiKey(evt.Hash);
        _keysHeld.Add(evt.Hash);
    }

    private void Apply(ApiKeyRevokedV1 evt)
    {
        if (_identity == null) return;
        _identity.SetApplies(evt.RevokedAt);
        _identity.ClearApiKey();
    }

    // The support thread is append-only; the only state it carries is the instant of the last message in each direction,
    // the guard that makes a redelivered or out-of-order command a no-op. Two timelines on purpose: a person writing twice
    // must never be held back by our answer, or the other way round.
    private void Apply(FeedbackSubmittedV1 evt) => _lastFeedbackApplies = CommandTime.AppliesOf(evt.Metadata) ?? _lastFeedbackApplies;
    private void Apply(SupportReplyPostedV1 evt) => _lastSupportReplyApplies = CommandTime.AppliesOf(evt.Metadata) ?? _lastSupportReplyApplies;
    private void Apply(SupportReplyPostedV2 evt) => _lastSupportReplyApplies = CommandTime.AppliesOf(evt.Metadata) ?? _lastSupportReplyApplies;

    // Closed is for good: the key goes with it, and nothing of the account's is recorded after it (no key, no message).
    private void Apply(AccountClosedV1 evt)
    {
        _identity?.ClearApiKey();
        _isClosed = true;
    }

    private void Apply(ObjectStoredV1 evt)
    {
        _objects[evt.Key] = (evt.Bytes, evt.Upload);
        _uploads.Add(evt.Upload);
    }

    private void Apply(ObjectDeletedV1 evt) => _objects.Remove(evt.Key);

    public void RecordObjectStored(RecordObjectStored cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (_identity == null || _isClosed || cmd.Bytes < 0) return;
        if (string.IsNullOrWhiteSpace(cmd.Key) || cmd.Key.Length > KeyMaxLength || string.IsNullOrWhiteSpace(cmd.Upload) || _uploads.Contains(cmd.Upload)) return;
        _objects.TryGetValue(cmd.Key, out var replaced);
        RaiseEvent(new ObjectStoredV1(cmd.Key, cmd.Bytes, replaced.Bytes, cmd.Upload, CommandTime.AppliesOf(cmd.Metadata) ?? utcNow, cmd.Metadata));
    }

    public void RecordObjectDeleted(RecordObjectDeleted cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (_identity == null || !_objects.TryGetValue(cmd.Key ?? string.Empty, out var held) || held.Upload != cmd.Upload) return;
        RaiseEvent(new ObjectDeletedV1(cmd.Key!, held.Bytes, CommandTime.AppliesOf(cmd.Metadata) ?? utcNow, cmd.Metadata));
    }

    public void RecordOutputFailure(RecordOutputFailure cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (_identity == null || _isClosed || _failedOutputs.Contains(cmd.Order)) return;
        var reason = InputText.Sanitise(cmd.Reason, CloseReasonMaxLength);
        if (reason is null) return;
        RaiseEvent(new OutputFailureRecordedV1(cmd.Order, reason, CommandTime.AppliesOf(cmd.Metadata) ?? utcNow, cmd.Metadata));
    }

    /// <summary>A key is a person's: a workspace takes none through these commands (spec#200 slice 6 gives it a shared key of its own).</summary>
    private bool TakesKeys => _identity is { Kind: AccountKind.Individual } && !_isClosed;

    /// <summary>Opens a person's account once: a redelivery, or a second sign-in, finds it open and adds nothing. An email that is not one is dropped; the account still opens.</summary>
    public void OnboardIndividual(OnboardIndividual cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        Ensure.NotNull(cmd.Metadata["$correlationId"], "$correlationId");
        Ensure.NotNullOrEmpty(cmd.UserId, nameof(cmd.UserId));

        if (_identity != null)
            return;

        var applies = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        RaiseEvent(new IndividualOnboardedV1(Emails.Normalise(cmd.Email) ?? string.Empty, applies, cmd.Metadata));
    }

    /// <summary>
    /// Opens a workspace's account under the id the platform minted, with the creator as its owner and nothing but its name. An
    /// account that already holds the id (a redelivery, or a person's) adds nothing: a workspace never takes one over. An id that
    /// is not the platform's (not a lower-case UUID), a name that is not usable or no creator raises nothing.
    /// </summary>
    public void OnboardWorkspace(CreateWorkspace cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        Ensure.NotNull(cmd.Metadata["$correlationId"], "$correlationId");

        if (_identity != null)
            return;
        if (!Workspaces.IsCanonicalId(cmd.Metadata["$correlationId"]))
            return;
        if (Workspaces.Person(cmd.TenantId) is not { } owner)
            return;
        if (InputText.Sanitise(cmd.Name, Workspaces.NameMaxLength) is not { } name)
            return;

        RaiseEvent(new WorkspaceOnboardedV1(name, owner, CommandTime.AppliesOf(cmd.Metadata) ?? utcNow, cmd.Metadata));
    }

    /// <summary>
    /// The legal entity the account's invoices name, on either kind of account, whole. The same identity again raises nothing;
    /// one an invoice could not carry raises nothing; a closed account takes none; a command stamped at or before the account's
    /// last change is a replay.
    /// </summary>
    public void SetBillingIdentity(SetBillingIdentity cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        Ensure.NotNullOrWhiteSpace(cmd.TenantId, nameof(cmd.TenantId));

        if (_identity == null || _isClosed)
            return;
        if (BillingIdentity.Normalise(cmd.LegalName, cmd.RegistrationNumber, cmd.AddressLines, cmd.Country, cmd.BillingEmail) is not { } billing)
            return;
        if (billing.Same(_identity.BillingIdentity))
            return;
        if (IsOldCommand(cmd, utcNow))
            return;

        var at = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        RaiseEvent(new BillingIdentitySetV1(billing.LegalName, billing.RegistrationNumber, billing.AddressLines, billing.Country, billing.BillingEmail, at, cmd.Metadata));
    }

    /// <summary>
    /// One of the account's own settings (behavioralstate/spec#148 decision 9), each its own timeline: a value it already
    /// holds, or a command stamped at or before that setting's last change, appends nothing; a closed account takes none.
    /// What a setting means and the values it takes are the edge's catalogue, which refuses in words first.
    /// </summary>
    public void SetSetting(SetSetting cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        Ensure.NotNullOrWhiteSpace(cmd.TenantId, nameof(cmd.TenantId));

        if (_identity == null || _isClosed)
            return;
        if (cmd.Name is not { Length: <= ConfiguringPlatform.NameMaxLength } || !ConfiguringPlatform.IsSettingName(cmd.Name))
            return;
        var value = InputText.Sanitise(cmd.Value, SettingValueMaxLength)?.Trim();
        if (string.IsNullOrEmpty(value))
            return;
        var at = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        if (_settings.TryGetValue(cmd.Name, out var held) && (at <= held.SetAt || string.Equals(held.Value, value, StringComparison.Ordinal)))
            return;
        RaiseEvent(new TenantSettingSetV1(cmd.Name, value, at, cmd.Metadata));
    }

    /// <summary>
    /// The person's own key for a model provider, recorded encrypted with its last four characters. A closed account takes none; a
    /// provider or key the edge would have refused, or a command stamped at or before the last change of that provider's key,
    /// appends nothing.
    /// </summary>
    public void SetModelProviderKey(SetModelProviderKey cmd, IEncryptionService encryption, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        Ensure.NotNull(encryption, nameof(encryption));
        Ensure.NotNullOrWhiteSpace(cmd.TenantId, nameof(cmd.TenantId));

        if (_identity == null || _isClosed)
            return;
        var provider = ModelProviders.ValidProvider(cmd.Provider);
        var key = ModelProviders.ValidKey(cmd.ProviderKey);
        if (provider is null || key is null)
            return;
        var at = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        if (_modelKeys.TryGetValue(provider, out var held) && at <= held.At)
            return;
        RaiseEvent(new ModelProviderKeySetV1(provider, encryption.Encrypt(key), ModelProviders.HintOf(key), at, cmd.Metadata));
    }

    /// <summary>Drops the person's own key for a model provider: an account holding none, or a command stamped at or before its last change, appends nothing.</summary>
    public void ClearModelProviderKey(ClearModelProviderKey cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        Ensure.NotNullOrWhiteSpace(cmd.TenantId, nameof(cmd.TenantId));

        if (_identity == null || ModelProviders.ValidProvider(cmd.Provider) is not { } provider)
            return;
        var at = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        if (!_modelKeys.TryGetValue(provider, out var held) || !held.Held || at <= held.At)
            return;
        RaiseEvent(new ModelProviderKeyClearedV1(provider, at, cmd.Metadata));
    }

    public void SubmitFeedback(SubmitFeedback cmd)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        Ensure.NotNullOrEmpty(cmd.FeedbackId, nameof(cmd.FeedbackId));
        Ensure.NotNullOrEmpty(cmd.TenantId, nameof(cmd.TenantId));

        if (_identity == null || _isClosed)
            return;

        // Reject replayed/out-of-order commands: anything not strictly newer than the last feedback
        var applies = CommandTime.AppliesOf(cmd.Metadata);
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

        // A reply is addressed to an account: none, nothing to reply to; a closed one is not written to.
        if (_identity == null || _isClosed)
            return;

        // Reject replayed/out-of-order commands: anything not strictly newer than the last reply.
        // Guarded independently of feedback so a user message and our reply can never starve
        // each other (they interleave in one thread but are two separate command timelines).
        var applies = CommandTime.AppliesOf(cmd.Metadata);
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
    /// names nobody is nobody's and is not recorded. Raises V2 beside V1, which is the platform credential's and stays as it is.
    /// </summary>
    public void SubmitSupportReply(SubmitSupportReply cmd)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        Ensure.NotNullOrEmpty(cmd.ReplyId, nameof(cmd.ReplyId));
        Ensure.NotNullOrEmpty(cmd.TenantId, nameof(cmd.TenantId));

        if (_identity == null || _isClosed)
            return;

        if (string.IsNullOrWhiteSpace(cmd.AuthorId))
            return;

        var applies = CommandTime.AppliesOf(cmd.Metadata);
        if (applies != null && _lastSupportReplyApplies != null && applies <= _lastSupportReplyApplies)
            return;

        var message = cmd.Message?.Trim();
        if (string.IsNullOrWhiteSpace(message) || message.Length > FeedbackMaxLength)
            return;

        RaiseEvent(new SupportReplyPostedV2(cmd.ReplyId, message, cmd.AuthorId.Trim(), InputText.Sanitise(cmd.AuthorEmail, Emails.MaxLength) ?? string.Empty, _email, cmd.Metadata));
    }

    /// <summary>
    /// A key minted on the account page replaces the one the account held. A closed account takes none, and a workspace takes
    /// none (its shared key is spec#200 slice 6); a command stamped at or before the account's last change is a replay.
    /// </summary>
    public void GenerateApiKey(GenerateApiKey cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        Ensure.NotNullOrWhiteSpace(cmd.TenantId, nameof(cmd.TenantId));
        Ensure.NotNullOrWhiteSpace(cmd.Hash, nameof(cmd.Hash));

        if (!TakesKeys)
            return;

        if (IsOldCommand(cmd, utcNow))
            return;

        RaiseEvent(new ApiKeyGeneratedV1(cmd.Hash, cmd.Metadata, InputText.Sanitise(cmd.Label, Registering.AgentLabelMaxLength)));
    }

    /// <summary>
    /// Revokes the key the account holds: the agent holding it stops working as soon as the projection lands. No key (none was
    /// minted, a revoke already took it, the close took it), no account, or a command stamped at or before the account's last
    /// change raises nothing.
    /// </summary>
    public void RevokeApiKey(RevokeApiKey cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        Ensure.NotNullOrWhiteSpace(cmd.TenantId, nameof(cmd.TenantId));

        if (_identity?.ApiKey == null || _isClosed)
            return;
        if (IsOldCommand(cmd, utcNow))
            return;

        RaiseEvent(new ApiKeyRevokedV1(CommandTime.AppliesOf(cmd.Metadata) ?? utcNow, cmd.Metadata));
    }

    /// <summary>
    /// Closes a person's account for good. The key goes with it, so the agent holding it stops working as soon as the projection
    /// lands: a closed account must not keep acting. Closing twice raises nothing; there is no reopening, and a command for an
    /// account that was never onboarded is a no-op like every other. No key comes after it either: neither
    /// <see cref="GenerateApiKey"/> nor <see cref="RecordRegistrationKey"/> records one for a closed account (an agent's
    /// registration still completes, with nothing to redeem), and no message lands on it. A workspace's account does not close
    /// here: it would leave its people open. <see cref="CloseWorkspace"/> closes it, with them.
    /// </summary>
    public void CloseAccount(CloseAccount cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        Ensure.NotNullOrWhiteSpace(cmd.TenantId, nameof(cmd.TenantId));

        if (_identity == null || _isClosed || _identity.Kind == AccountKind.Workspace)
            return;

        var at = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        RaiseEvent(new AccountClosedV1(InputText.Sanitise(cmd.Reason, CloseReasonMaxLength), at, cmd.Metadata));
    }

    /// <summary>
    /// A workspace's account closes with its people, in the same act: the people decide (only the owner closes, or the last one
    /// out), and the Worker calls this once they have. Only a workspace's, once.
    /// </summary>
    public void CloseWorkspace(CloseWorkspace cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));

        if (_identity is not { Kind: AccountKind.Workspace } || _isClosed)
            return;

        var at = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        RaiseEvent(new AccountClosedV1(InputText.Sanitise(cmd.Reason, CloseReasonMaxLength) ?? "workspace closed", at, cmd.Metadata));
    }

    /// <summary>
    /// The key an agent claimed through an approved registration (called by Registering.Claim): records the
    /// hash on THIS account exactly like GenerateApiKey does, labelled with the agent. Idempotent on the hash, held now
    /// or ever (a key is 256 random bits, so no other claim carries it): a redelivered claim after a crash between the two
    /// saves raises nothing here and lets the registration step complete, even when a revoke or a newer key landed on the
    /// account in between. The metadata is rebuilt for the account stream ($correlationId and tenant-id = this
    /// tenant): the claim command's own metadata is keyed on the REGISTRATION id, which a projection
    /// must never see as a tenant. No account, a closed one, or a workspace: silent no-op.
    /// </summary>
    public void RecordRegistrationKey(string keyHash, string keyLabel, IDictionary<string, string> claimMetadata, DateTime utcNow)
    {
        Ensure.NotNull(claimMetadata, nameof(claimMetadata));
        if (!TakesKeys) return;
        if (!CommandTime.IsSha256Hex(keyHash)) return;
        if (_keysHeld.Contains(keyHash)) return;
        var at = CommandTime.AppliesOf(claimMetadata) ?? utcNow;
        var metadata = new Dictionary<string, string>(claimMetadata)
        {
            ["$correlationId"] = _identity.Id,
            ["tenant-id"] = _identity.Id,
            ["$applies"] = at.ToString("O")
        };
        RaiseEvent(new ApiKeyGeneratedV1(keyHash, metadata, InputText.Sanitise(keyLabel, Registering.AgentLabelMaxLength) ?? string.Empty));
    }

    /// <summary>A command stamped at or before the account's last change is a queue redelivery or an out-of-order replay.</summary>
    private bool IsOldCommand(Command cmd, DateTime utcNow)
    {
        if (_identity == null)
            return false;
        var applies = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        return applies <= _identity.Applies;
    }
}
