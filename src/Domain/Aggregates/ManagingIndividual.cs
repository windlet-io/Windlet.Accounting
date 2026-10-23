using Domain.Aggregates.Entities;
using Domain.Commands;
using Domain.Events;
using Domain.Services;
using Evento;

namespace Domain.Aggregates;

/// <summary>
/// The account (tenant): onboarded once, holding at most ONE API key, its support thread, and closed for good. Every guard
/// is a silent no-op: the edge refuses in words first, and what reaches here that cannot apply is not domain history.
/// </summary>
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
        RegisterTransition<ApiKeyGeneratedV1>(Apply);
        RegisterTransition<FeedbackSubmittedV1>(Apply);
        RegisterTransition<SupportReplyPostedV1>(Apply);
        RegisterTransition<SupportReplyPostedV2>(Apply);
        RegisterTransition<AccountClosedV1>(Apply);
    }

    public static ManagingIndividual Create() => new();

    private void Apply(IndividualOnboardedV1 evt)
    {
        _individualIdentity = new IndividualIdentity(evt.Metadata["$correlationId"], evt.Email, evt.OnboardedAt);
        _email = evt.Email ?? string.Empty;
    }

    private void Apply(ApiKeyGeneratedV1 evt)
    {
        if (_individualIdentity == null) return;
        if (CommandTime.AppliesOf(evt.Metadata) is { } applies)
            _individualIdentity.SetApplies(applies);
        _individualIdentity.SetApiKey(evt.Hash);
    }

    // The support thread is append-only; the only state it carries is the instant of the last message in each direction,
    // the guard that makes a redelivered or out-of-order command a no-op. Two timelines on purpose: a person writing twice
    // must never be held back by our answer, or the other way round.
    private void Apply(FeedbackSubmittedV1 evt) => _lastFeedbackApplies = CommandTime.AppliesOf(evt.Metadata) ?? _lastFeedbackApplies;
    private void Apply(SupportReplyPostedV1 evt) => _lastSupportReplyApplies = CommandTime.AppliesOf(evt.Metadata) ?? _lastSupportReplyApplies;
    private void Apply(SupportReplyPostedV2 evt) => _lastSupportReplyApplies = CommandTime.AppliesOf(evt.Metadata) ?? _lastSupportReplyApplies;

    // Closed is for good: the key goes with it, and nothing of the person's is recorded after it (no key, no message).
    private void Apply(AccountClosedV1 evt)
    {
        _individualIdentity?.ClearApiKey();
        _isClosed = true;
    }

    /// <summary>Opens the account once: a redelivery, or a second sign-in, finds it open and adds nothing. An email that is not one is dropped; the account still opens.</summary>
    public void OnboardIndividual(OnboardIndividual cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        Ensure.NotNull(cmd.Metadata["$correlationId"], "$correlationId");
        Ensure.NotNullOrEmpty(cmd.UserId, nameof(cmd.UserId));

        if (_individualIdentity != null)
            return;

        var applies = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        RaiseEvent(new IndividualOnboardedV1(Emails.Normalise(cmd.Email) ?? string.Empty, applies, cmd.Metadata));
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
        if (_individualIdentity == null || _isClosed)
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

        if (_individualIdentity == null || _isClosed)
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

    /// <summary>A key minted on the account page replaces the one the account held. A closed account takes none; a command stamped at or before the account's last change is a replay.</summary>
    public void GenerateApiKey(GenerateApiKey cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        Ensure.NotNullOrWhiteSpace(cmd.TenantId, nameof(cmd.TenantId));
        Ensure.NotNullOrWhiteSpace(cmd.Hash, nameof(cmd.Hash));

        if (_individualIdentity == null || _isClosed)
            return;

        if (IsOldCommand(cmd, utcNow))
            return;

        RaiseEvent(new ApiKeyGeneratedV1(cmd.Hash, cmd.Metadata));
    }

    /// <summary>
    /// Closes the account for good. The key goes with it, so the agent holding it stops working as soon as the projection
    /// lands: a closed account must not keep acting. Closing twice raises nothing; there is no reopening, and a command
    /// for an account that was never onboarded is a no-op like every other. No key comes after it either: neither
    /// <see cref="GenerateApiKey"/> nor <see cref="RecordRegistrationKey"/> records one for a closed account (an agent's
    /// registration still completes, with nothing to redeem), and no message lands on it.
    /// </summary>
    public void CloseAccount(CloseAccount cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        Ensure.NotNullOrWhiteSpace(cmd.TenantId, nameof(cmd.TenantId));

        if (_individualIdentity == null || _isClosed)
            return;

        var at = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        RaiseEvent(new AccountClosedV1(InputText.Sanitise(cmd.Reason, CloseReasonMaxLength), at, cmd.Metadata));
    }

    /// <summary>
    /// The key an agent claimed through an approved registration (called by Registering.Claim): records the
    /// hash on THIS account exactly like GenerateApiKey does, labelled with the agent. Idempotent on the hash:
    /// a redelivered claim after a crash between the two saves raises nothing here and lets the registration
    /// step complete. The metadata is rebuilt for the account stream ($correlationId and tenant-id = this
    /// tenant): the claim command's own metadata is keyed on the REGISTRATION id, which a projection
    /// must never see as a tenant. No account, or a closed one: silent no-op.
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

    /// <summary>A command stamped at or before the account's last change is a queue redelivery or an out-of-order replay.</summary>
    private bool IsOldCommand(Command cmd, DateTime utcNow)
    {
        if (_individualIdentity == null)
            return false;
        var applies = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        return applies <= _individualIdentity.Applies;
    }
}
