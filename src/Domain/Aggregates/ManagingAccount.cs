using System.Security.Cryptography;
using System.Text;
using Domain.Aggregates.Entities;
using Domain.Aggregates.ValueObjects;
using Domain.Commands;
using Domain.Events;
using Domain.Services;
using Evento;

namespace Domain.Aggregates;

/// <summary>
/// The account (tenant) of either kind of identity (Windlet.Ui#23, decisions 1 and 5): a person's, keyed by their
/// sign-in's subject, or a workspace's, keyed by the id the platform minted. Onboarded once, holding the legal entity its
/// invoices name, its API keys up to <see cref="MaxKeys"/> (a person's: a workspace takes none here), its support thread, and closed for good. Every guard is a
/// silent no-op: the edge refuses in words first, and what reaches here that cannot apply is not domain history.
/// </summary>
public class ManagingAccount : AggregateBase
{
    public override string AggregateId => _identity?.Id ?? string.Empty;
    private AccountIdentity? _identity;
    private string _email = string.Empty;
    /// <summary>The idle stretches of its nodes the person was emailed of, or refused for good (<see cref="IdleNodeEmails.KeyOf"/>): neither is sent again.</summary>
    private readonly HashSet<string> _idleMailed = new(StringComparer.Ordinal);
    private bool _isClosed;
    /// <summary>Every message the thread holds, by its id: a redelivery is the same message again, whatever its stamp says.</summary>
    private readonly HashSet<string> _supportMessages = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>The answers whose email has come to nothing yet, by id, with the words the email says.</summary>
    private readonly Dictionary<string, string> _unsentReplies = new(StringComparer.OrdinalIgnoreCase);
    private int _unanswered;
    /// <summary>The ids of the keys the account holds now.</summary>
    private readonly HashSet<string> _keys = new(StringComparer.Ordinal);
    /// <summary>Every key hash the account has held: a command redelivered for one of them is the same command again, whatever came since.</summary>
    private readonly HashSet<string> _keysHeld = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (long Bytes, string Upload, int? Days, DateTime? Until, DateTime SetAt, DateTime StoredAt)> _objects = new(StringComparer.Ordinal);
    private readonly HashSet<string> _uploads = new(StringComparer.Ordinal);
    private readonly HashSet<string> _failedOutputs = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (string Value, DateTime SetAt)> _settings = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (bool Held, DateTime At)> _modelKeys = new(StringComparer.Ordinal);
    /// <summary>What the account said of each of its models (Windlet.Ui#276), for the anchor it was said for: each tag held or taken off, and its name, with when.</summary>
    private readonly Dictionary<string, ModelSaid> _models = new(StringComparer.Ordinal);

    private sealed class ModelSaid(string anchor, string? anchorKey)
    {
        public string Anchor { get; } = anchor;
        public string? AnchorKey { get; set; } = anchorKey;
        public Dictionary<string, (bool Held, DateTime At)> Tags { get; } = new(StringComparer.Ordinal);
        public DateTime NamedAt { get; set; } = DateTime.MinValue;
        public string? Name { get; set; }
        public bool Named { get; set; }
    }
    public long StoredBytes => _objects.Values.Sum(o => o.Bytes);
    public const int KeyMaxLength = 256;
    /// <summary>The most days an object's own value keeps it, counted from when it was stored, as storage.keep_days allows.</summary>
    public const int KeepDaysMost = 3650;
    /// <summary>The most agent keys an account holds at once; the edge refuses past it in words first.</summary>
    public const int MaxKeys = 10;
    /// <summary>The id of the key an <see cref="ApiKeyGeneratedV1"/> left: the one key an account held before it could hold several.</summary>
    public const string DefaultKeyId = "default";
    private const int SettingValueMaxLength = 256;
    private const int CloseReasonMaxLength = 200;

    public ManagingAccount()
    {
        RegisterTransition<IndividualOnboardedV1>(Apply);
        RegisterTransition<WorkspaceOnboardedV1>(Apply);
        RegisterTransition<BillingIdentitySetV1>(Apply);
        RegisterTransition<ApiKeyGeneratedV1>(Apply);
        RegisterTransition<ApiKeyRevokedV1>(Apply);
        RegisterTransition<ApiKeyGeneratedV2>(Apply);
        RegisterTransition<ApiKeyRevokedV2>(Apply);
        RegisterTransition<FeedbackSubmittedV1>(Apply);
        RegisterTransition<SupportReplyPostedV1>(Apply);
        RegisterTransition<SupportReplyPostedV2>(Apply);
        RegisterTransition<FeedbackSubmittedV2>(Apply);
        RegisterTransition<SupportReplyPostedV3>(Apply);
        RegisterTransition<SupportReplyEmailedV1>(evt => _unsentReplies.Remove(evt.ReplyId));
        RegisterTransition<SupportReplyEmailRejectedV1>(evt => _unsentReplies.Remove(evt.ReplyId));
        RegisterTransition<IdleNodeEmailedV1>(evt => _idleMailed.Add(IdleNodeEmails.KeyOf(evt.Node, evt.Since, evt.MemberId)));
        RegisterTransition<IdleNodeEmailRejectedV1>(evt => _idleMailed.Add(IdleNodeEmails.KeyOf(evt.Node, evt.Since, evt.MemberId)));
        RegisterTransition<AccountClosedV1>(Apply);
        RegisterTransition<ObjectStoredV1>(Apply);
        RegisterTransition<ObjectDeletedV1>(Apply);
        RegisterTransition<ObjectKeepSetV1>(Apply);
        RegisterTransition<OutputFailureRecordedV1>(evt => _failedOutputs.Add(evt.Order));
        RegisterTransition<TenantSettingSetV1>(evt => _settings[evt.Name] = (evt.Value, evt.SetAt));
        RegisterTransition<ModelProviderKeySetV1>(evt => _modelKeys[evt.Provider] = (true, evt.SetAt));
        RegisterTransition<ModelProviderKeyClearedV1>(evt => _modelKeys[evt.Provider] = (false, evt.ClearedAt));
        RegisterTransition<ModelTagAddedV1>(evt => SaidOf(evt.Model, evt.Anchor, evt.AnchorKey).Tags[evt.Tag] = (true, evt.AddedAt));
        RegisterTransition<ModelTagRemovedV1>(evt => SaidOf(evt.Model, evt.Anchor, evt.AnchorKey).Tags[evt.Tag] = (false, evt.RemovedAt));
        RegisterTransition<ModelNameSetV1>(Apply);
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
        _identity?.SetBillingIdentity(new BillingIdentity(evt.LegalName, evt.RegistrationNumber, evt.AddressLines, evt.Country, evt.BillingEmail, evt.PostalCode, evt.State), evt.SetAt);

    private void Apply(ApiKeyGeneratedV1 evt)
    {
        if (_identity == null) return;
        if (CommandTime.AppliesOf(evt.Metadata) is { } applies)
            _identity.SetApplies(applies);
        _keys.Add(DefaultKeyId);
        _keysHeld.Add(evt.Hash);
    }

    private void Apply(ApiKeyRevokedV1 evt)
    {
        if (_identity == null) return;
        _identity.SetApplies(evt.RevokedAt);
        _keys.Remove(DefaultKeyId);
    }

    private void Apply(ApiKeyGeneratedV2 evt)
    {
        if (_identity == null) return;
        if (CommandTime.AppliesOf(evt.Metadata) is { } applies)
            _identity.SetApplies(applies);
        _keys.Add(evt.KeyId);
        _keysHeld.Add(evt.Hash);
    }

    private void Apply(ApiKeyRevokedV2 evt)
    {
        if (_identity == null) return;
        _identity.SetApplies(evt.RevokedAt);
        _keys.Remove(evt.KeyId);
    }

    // The support thread is append-only: what it carries is the ids it holds, how many of the person's messages wait for an
    // answer, and the answers not yet emailed. V1 and V2 are history, for replay: nothing raises them, and their answers were never emailed.
    private void Apply(FeedbackSubmittedV1 evt) => Heard(evt.FeedbackId);
    private void Apply(FeedbackSubmittedV2 evt) => Heard(evt.FeedbackId);
    private void Apply(SupportReplyPostedV1 evt) => Answered(evt.ReplyId);
    private void Apply(SupportReplyPostedV2 evt) => Answered(evt.ReplyId);

    private void Apply(SupportReplyPostedV3 evt)
    {
        Answered(evt.ReplyId);
        _unsentReplies[evt.ReplyId] = evt.Message;
    }

    private void Heard(string id)
    {
        _supportMessages.Add(id);
        _unanswered++;
    }

    private void Answered(string id)
    {
        _supportMessages.Add(id);
        _unanswered = 0;
    }

    // Closed is for good: its keys go with it, and nothing of the account's is recorded after it (no key, no message).
    private void Apply(AccountClosedV1 evt)
    {
        _keys.Clear();
        _isClosed = true;
    }

    private void Apply(ObjectStoredV1 evt)
    {
        _objects[evt.Key] = (evt.Bytes, evt.Upload, null, null, DateTime.MinValue, evt.StoredAt);
        _uploads.Add(evt.Upload);
    }

    private void Apply(ObjectDeletedV1 evt) => _objects.Remove(evt.Key);

    private void Apply(ObjectKeepSetV1 evt)
    {
        if (_objects.TryGetValue(evt.Key, out var held)) _objects[evt.Key] = held with { Days = evt.Days, Until = evt.Until, SetAt = evt.SetAt };
    }

    public void RecordObjectStored(RecordObjectStored cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (_identity == null || _isClosed || cmd.Bytes < 0) return;
        if (string.IsNullOrWhiteSpace(cmd.Key) || cmd.Key.Length > KeyMaxLength || string.IsNullOrWhiteSpace(cmd.Upload) || _uploads.Contains(cmd.Upload)) return;
        _objects.TryGetValue(cmd.Key, out var replaced);
        var now = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        RaiseEvent(new ObjectStoredV1(cmd.Key, cmd.Bytes, replaced.Bytes, cmd.Upload, now, cmd.Metadata));
        if (cmd.KeepDays is { } days && days is >= 0 and <= KeepDaysMost) RaiseEvent(new ObjectKeepSetV1(cmd.Key, days, null, now, cmd.Metadata));
    }

    /// <summary>
    /// One object's own value of how long it is kept (Windlet.Ui#248), for the upload the key holds now: a key stored again since is another
    /// object, which keeps none of it. Days or Until, never both; neither gives it back to the account's value. The same value again records nothing,
    /// and nor does a command stamped at or before the value held, so a redelivered older one never undoes a later one.
    /// </summary>
    public void SetObjectKeep(SetObjectKeep cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (_identity == null || _isClosed || !_objects.TryGetValue(cmd.Key ?? string.Empty, out var held) || held.Upload != cmd.Upload) return;
        if (cmd.Days is not null && cmd.Until is not null || cmd.Days is < 0 or > KeepDaysMost) return;
        var until = cmd.Until?.ToUniversalTime();
        var at = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        if (at <= held.SetAt || held.Days == cmd.Days && held.Until == until) return;
        RaiseEvent(new ObjectKeepSetV1(cmd.Key!, cmd.Days, until, at, cmd.Metadata));
    }

    private ModelSaid SaidOf(string model, string anchor, string? anchorKey)
    {
        if (!_models.TryGetValue(model, out var said) || said.Anchor != anchor) return _models[model] = new ModelSaid(anchor, anchorKey);
        said.AnchorKey = anchorKey;
        return said;
    }

    private void Apply(ModelNameSetV1 evt)
    {
        var said = SaidOf(evt.Model, evt.Anchor, evt.AnchorKey);
        (said.Name, said.Named, said.NamedAt) = (evt.Name, true, evt.SetAt);
    }

    private ModelSaid? HeldOf(string model, string anchor) => _models.TryGetValue(model, out var said) && said.Anchor == anchor ? said : null;

    private bool TakesModel(string? model, string? anchor, string? anchorKey) =>
        _identity != null && !_isClosed && ModelFacts.IsModel(model) && ModelFacts.IsAnchor(anchor) && Anchors(model!, anchor!, anchorKey);

    private bool Anchors(string model, string anchor, string? anchorKey)
    {
        if (model.StartsWith(ModelFacts.OrdersPrefix, StringComparison.Ordinal)) return anchorKey is null && model.StartsWith($"{ModelFacts.OrdersPrefix}{anchor}/", StringComparison.Ordinal);
        if (!Holds(model, anchor, anchorKey, out var stored)) return false;
        if (!_models.TryGetValue(model, out var said) || said.Anchor == anchor) return true;
        return !Holds(model, said.Anchor, said.AnchorKey, out var heldStored) || stored > heldStored;
    }

    private bool Holds(string model, string anchor, string? key, out DateTime storedAt)
    {
        storedAt = default;
        if (key is null || !key.StartsWith(model, StringComparison.Ordinal) || key.IndexOf('/', model.Length) >= 0 || !_objects.TryGetValue(key, out var held) || held.Upload != anchor) return false;
        storedAt = held.StoredAt;
        return true;
    }

    /// <summary>
    /// One tag on one of the account's models (Windlet.Ui#276), for the anchor it was stored by: a model stored again since starts with none. At most
    /// <see cref="ModelFacts.TagsMost"/> held at once, <see cref="ModelFacts.HiddenTag"/> aside. A tag held already, or a command stamped at or before that tag's last change, records nothing, so
    /// a redelivered older one never undoes a later one and two tags sent at once both hold. An upload's anchor counts only while its AnchorKey, a file
    /// of the folder, still holds that upload, and over another anchor held only once that one's file no longer holds its upload or was stored before
    /// this one's, never at the same time; an order's only for its own output. So a late command for a model stored before never wipes what the one stored since holds.
    /// </summary>
    public void AddModelTag(AddModelTag cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (!TakesModel(cmd.Model, cmd.Anchor, cmd.AnchorKey) || !ModelFacts.IsTag(cmd.Tag)) return;
        var at = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        if (HeldOf(cmd.Model, cmd.Anchor) is { } said)
        {
            if (said.Tags.TryGetValue(cmd.Tag, out var held) && (held.Held || at <= held.At)) return;
            if (cmd.Tag != ModelFacts.HiddenTag && said.Tags.Count(t => t.Value.Held && t.Key != ModelFacts.HiddenTag) >= ModelFacts.TagsMost) return;
        }
        RaiseEvent(new ModelTagAddedV1(cmd.Model, cmd.Anchor, cmd.AnchorKey, cmd.Tag, at, cmd.Metadata));
    }

    /// <summary>One tag taken off one of the account's models (Windlet.Ui#276): a tag it does not hold, or a command stamped at or before that tag's last change, records nothing.</summary>
    public void RemoveModelTag(RemoveModelTag cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (!TakesModel(cmd.Model, cmd.Anchor, cmd.AnchorKey) || !ModelFacts.IsTag(cmd.Tag)) return;
        var at = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        if (HeldOf(cmd.Model, cmd.Anchor) is not { } said || !said.Tags.TryGetValue(cmd.Tag, out var held) || !held.Held || at <= held.At) return;
        RaiseEvent(new ModelTagRemovedV1(cmd.Model, cmd.Anchor, cmd.AnchorKey, cmd.Tag, at, cmd.Metadata));
    }

    /// <summary>
    /// A person's name for one of the account's models (Windlet.Ui#276), or none to give it back the name made for it; recorded even when none was
    /// given before, since it then stands over a name the market held for one of its files. The name it holds, or a command stamped at or before its last name, records nothing.
    /// </summary>
    public void SetModelName(SetModelName cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (!TakesModel(cmd.Model, cmd.Anchor, cmd.AnchorKey)) return;
        string? name = null;
        if (cmd.Name is { } raw && raw.Trim().Length > 0 && (name = InputText.Sanitise(raw, ModelFacts.NameMaxLength)) is null) return;
        var at = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        if (HeldOf(cmd.Model, cmd.Anchor) is { Named: true } said && (at <= said.NamedAt || said.Name == name)) return;
        RaiseEvent(new ModelNameSetV1(cmd.Model, cmd.Anchor, cmd.AnchorKey, name, at, cmd.Metadata));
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

    /// <summary>A key is a person's: a workspace takes none through these commands (Windlet.Ui#93 slice 6 gives it a shared key of its own).</summary>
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
        if (BillingIdentity.Normalise(cmd.LegalName, cmd.RegistrationNumber, cmd.AddressLines, cmd.Country, cmd.BillingEmail, cmd.PostalCode, cmd.State) is not { } billing)
            return;
        if (billing.Same(_identity.BillingIdentity))
            return;
        if (IsOldCommand(cmd, utcNow))
            return;

        var at = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        RaiseEvent(new BillingIdentitySetV1(billing.LegalName, billing.RegistrationNumber, billing.AddressLines, billing.Country, billing.BillingEmail, at, cmd.Metadata, billing.PostalCode, billing.State));
    }

    /// <summary>
    /// One of the account's own settings (Windlet.Ui#47 decision 9), each its own timeline: a value it already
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

        if (!TakesSupportMessage(cmd.FeedbackId) || _unanswered >= SupportMessages.MaxUnanswered)
            return;
        if (SupportMessages.CleanMessage(cmd.Message) is not { } message)
            return;

        RaiseEvent(new FeedbackSubmittedV2(cmd.FeedbackId.ToLowerInvariant(), message, SupportMessages.CleanPage(cmd.Page),
            SupportMessages.CleanContext(cmd.Context), SupportMessages.CleanTrail(cmd.Trail), cmd.Metadata));
    }

    /// <summary>An administrator's own answer: an answer that names nobody is nobody's and is not recorded.</summary>
    public void SubmitSupportReply(SubmitSupportReply cmd)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        Ensure.NotNullOrEmpty(cmd.ReplyId, nameof(cmd.ReplyId));
        Ensure.NotNullOrEmpty(cmd.TenantId, nameof(cmd.TenantId));

        if (!TakesSupportMessage(cmd.ReplyId) || !cmd.Metadata.TryGetValue("sender-id", out var by) || string.IsNullOrWhiteSpace(by))
            return;
        if (SupportMessages.CleanMessage(cmd.Message) is not { } message)
            return;

        RaiseEvent(new SupportReplyPostedV3(cmd.ReplyId.ToLowerInvariant(), message, cmd.Metadata));
    }

    /// <summary>The thread is a person's, with an address to answer to; a closed account is not written to.</summary>
    private bool TakesSupportMessage(string id) =>
        _identity is { Kind: AccountKind.Individual } && !_isClosed && !_supportMessages.Contains(id);

    /// <summary>
    /// The email an answer is due, or null when none is: the Worker sends it, since the aggregate does no I/O, and hands what came of
    /// it to <see cref="RecordSupportReplyEmail"/>. An account with no address has nowhere to send it, for good, and that is recorded here.
    /// </summary>
    public EmailMessage? SupportReplyEmailFor(SendSupportReplyEmail cmd, string siteUrl, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (_identity == null || _isClosed || !_unsentReplies.TryGetValue(cmd.ReplyId ?? string.Empty, out var answer)) return null;
        if (_email.Length > 0) return SupportEmails.Compose(_email, answer, siteUrl);
        RaiseEvent(new SupportReplyEmailRejectedV1(cmd.ReplyId!.ToLowerInvariant(), "no address", CommandTime.AppliesOf(cmd.Metadata) ?? utcNow, cmd.Metadata));
        return null;
    }

    /// <summary>
    /// The email a person is due when a node of their own account sits idle (Windlet.Ui#204), or null when none is: an account that is not a
    /// person's (a workspace's people are emailed by its own aggregate), closed, with no address, already emailed or refused for this
    /// stretch, or a command that names no node or a stretch that has not begun. The Worker sends it and hands what came of it to
    /// <see cref="RecordIdleNodeEmail"/>.
    /// </summary>
    public EmailMessage? IdleNodeEmailFor(SendIdleNodeEmail cmd, string siteUrl, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (_identity is not { Kind: AccountKind.Individual } || _isClosed || _email.Length == 0) return null;
        if (!IdleNodeEmails.Tellable(cmd, CommandTime.AppliesOf(cmd.Metadata) ?? utcNow)) return null;
        return _idleMailed.Contains(IdleNodeEmails.KeyOf(cmd.Node, cmd.Since, AggregateId)) ? null : IdleNodeEmails.Compose(_email, cmd.Node, null, cmd.Since, siteUrl);
    }

    /// <summary>What came of the email: accepted or refused for good becomes history, never sent again; a transient failure records nothing, so it is tried again.</summary>
    public void RecordIdleNodeEmail(SendIdleNodeEmail cmd, EmailDeliveryResult result, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(result, nameof(result));
        if (_identity == null || _idleMailed.Contains(IdleNodeEmails.KeyOf(cmd.Node, cmd.Since, AggregateId))) return;
        var at = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        var since = cmd.Since.ToUniversalTime();
        if (result.Outcome == EmailDeliveryOutcome.Sent) RaiseEvent(new IdleNodeEmailedV1(cmd.Node, since, AggregateId, 0, at, cmd.Metadata));
        else if (result.Outcome == EmailDeliveryOutcome.Rejected) RaiseEvent(new IdleNodeEmailRejectedV1(cmd.Node, since, AggregateId, 0, $"HTTP {result.StatusCode}", at, cmd.Metadata));
    }

    /// <summary>What came of the email: accepted or refused for good becomes history, never sent again; a transient failure records nothing, so it is tried again.</summary>
    public void RecordSupportReplyEmail(SendSupportReplyEmail cmd, EmailDeliveryResult result, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(result, nameof(result));
        var id = cmd.ReplyId.ToLowerInvariant();
        var at = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        if (result.Outcome == EmailDeliveryOutcome.Sent) RaiseEvent(new SupportReplyEmailedV1(id, at, cmd.Metadata));
        else if (result.Outcome == EmailDeliveryOutcome.Rejected) RaiseEvent(new SupportReplyEmailRejectedV1(id, $"HTTP {result.StatusCode}", at, cmd.Metadata));
    }

    /// <summary>
    /// A key minted on the account page, added beside those the account holds. A closed account takes none, and a workspace takes
    /// none (its shared key is Windlet.Ui#93 slice 6). Idempotent on the hash, held now or ever; an account at <see cref="MaxKeys"/>
    /// raises nothing. The command's stamp decides nothing: a mint and a sign-in may cross, and both keys stand.
    /// </summary>
    public void GenerateApiKey(GenerateApiKey cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        Ensure.NotNullOrWhiteSpace(cmd.TenantId, nameof(cmd.TenantId));
        Ensure.NotNullOrWhiteSpace(cmd.Hash, nameof(cmd.Hash));

        if (!TakesKeys || _keysHeld.Contains(cmd.Hash) || _keys.Count >= MaxKeys)
            return;

        RaiseEvent(new ApiKeyGeneratedV2(KeyIdOf(cmd.Hash), cmd.Hash, InputText.Sanitise(cmd.Label, Registering.AgentLabelMaxLength) ?? string.Empty, cmd.Metadata));
    }

    /// <summary>A key's id, the same whichever redelivery raises it: from its hash, and telling nothing of it.</summary>
    private static string KeyIdOf(string hash) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(hash)))[..16];

    /// <summary>
    /// Revokes the key the command names: the agent holding it stops working as soon as the projection lands, and the others
    /// stand. A key the account does not hold (a revoke already took it, the close took it) or no account raises nothing. The
    /// id says which key, so the command's stamp decides nothing: a sign-in crossing it does not save the key it names.
    /// </summary>
    public void RevokeApiKey(RevokeApiKey cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        Ensure.NotNullOrWhiteSpace(cmd.TenantId, nameof(cmd.TenantId));

        if (_identity == null || _isClosed || !_keys.Contains(cmd.KeyId ?? string.Empty))
            return;

        RaiseEvent(new ApiKeyRevokedV2(cmd.KeyId!, CommandTime.AppliesOf(cmd.Metadata) ?? utcNow, cmd.Metadata));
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
    /// hash on THIS account exactly like GenerateApiKey does, labelled with the agent, beside those it holds. Idempotent on the
    /// hash, held now or ever (a key is 256 random bits, so no other claim carries it): a redelivered claim after a crash between
    /// the two saves raises nothing here and lets the registration step complete, even when a revoke landed on the account in
    /// between. An account at <see cref="MaxKeys"/> raises nothing and answers false, so the registration stays approved rather than complete with no key. The metadata is rebuilt for the account stream ($correlationId and tenant-id = this
    /// tenant): the claim command's own metadata is keyed on the REGISTRATION id, which a projection
    /// must never see as a tenant. No account, a closed one, or a workspace: silent no-op.
    /// </summary>
    public bool RecordRegistrationKey(string keyHash, string keyLabel, IDictionary<string, string> claimMetadata, DateTime utcNow)
    {
        Ensure.NotNull(claimMetadata, nameof(claimMetadata));
        if (!TakesKeys) return true;
        if (!CommandTime.IsSha256Hex(keyHash)) return true;
        if (_keysHeld.Contains(keyHash)) return true;
        if (_keys.Count >= MaxKeys) return false;
        var at = CommandTime.AppliesOf(claimMetadata) ?? utcNow;
        var metadata = new Dictionary<string, string>(claimMetadata)
        {
            ["$correlationId"] = _identity.Id,
            ["tenant-id"] = _identity.Id,
            ["$applies"] = at.ToString("O")
        };
        RaiseEvent(new ApiKeyGeneratedV2(KeyIdOf(keyHash), keyHash, InputText.Sanitise(keyLabel, Registering.AgentLabelMaxLength) ?? string.Empty, metadata));
        return true;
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
