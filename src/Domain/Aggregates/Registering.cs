using Domain.Commands;
using Domain.Events;
using Domain.Services;
using Evento;

namespace Domain.Aggregates;

/// <summary>
/// An agent's self-onboarding, RFC 8628 shaped: requested (pending, with a user code the human types)
/// → approved by a signed-in human for THEIR account | denied → claimed once by the token endpoint.
/// Stream key = the registration id = the agent's device code. Every guard is a silent no-op (the
/// Worker logs the state it found); nothing here is a failure event — a wrong code or a late click is
/// not domain history. The key hash never lives here: the claim puts it on the ACCOUNT (ManagingAccount).
/// Only the id and the command handlers are public — the state is the events' business (the Synchroniser
/// projects it), never another class's.
/// </summary>
public class Registering : AggregateBase
{
    private const string Pending = "pending";
    private const string Approved = "approved";
    private const string Denied = "denied";
    private const string Claimed = "claimed";

    public const int AgentLabelMaxLength = 80;
    private const int EmailMaxLength = 256;
    /// <summary>A connection's name (BEST 0.9.17): one word of lower-case letters, digits and hyphens, at most 64 characters (<c>\z</c>, since <c>$</c> also matches before a final newline).</summary>
    private static readonly System.Text.RegularExpressions.Regex ConnectionName = new(@"^[a-z0-9][a-z0-9-]{0,63}\z", System.Text.RegularExpressions.RegexOptions.Compiled);
    private const int ReasonMaxLength = 500;

    private string _id = string.Empty;
    public override string AggregateId => _id;

    private string _status = string.Empty;
    private string _userCode = string.Empty;
    private string _agentLabel = string.Empty;
    private DateTime _expiresAt;
    private string? _tenantId;
    private bool Exists => _id.Length > 0;

    public Registering()
    {
        RegisterTransition<RegistrationRequestedV1>(Apply);
        RegisterTransition<RegistrationApprovedV1>(Apply);
        RegisterTransition<RegistrationDeniedV1>(Apply);
        RegisterTransition<RegistrationClaimedV1>(Apply);
    }

    public static Registering Create() => new();

    private void Apply(RegistrationRequestedV1 evt)
    {
        _id = evt.Metadata["$correlationId"];
        _status = Pending;
        _agentLabel = evt.AgentLabel;
        _userCode = evt.UserCode;
        _expiresAt = evt.ExpiresAt;
    }

    private void Apply(RegistrationApprovedV1 evt)
    {
        _status = Approved;
        _tenantId = evt.TenantId;
    }

    private void Apply(RegistrationDeniedV1 evt)
    {
        _status = Denied;
        _tenantId = evt.TenantId;
    }

    private void Apply(RegistrationClaimedV1 evt)
    {
        _status = Claimed;
    }

    /// <summary>
    /// Mints the pending registration. <paramref name="userCode"/> and <paramref name="now"/> come from the
    /// caller (Worker seams, so tests are deterministic); <paramref name="ttl"/> is the platform's window.
    /// </summary>
    public void Request(RequestRegistration cmd, string userCode, TimeSpan ttl, DateTime now)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        Ensure.NotNullOrWhiteSpace(cmd.CorrelationId, nameof(cmd.CorrelationId));
        if (Exists) return; // a redelivered request re-projects the same registration
        if (!Guid.TryParse(cmd.CorrelationId, out var id) || id == Guid.Empty) return;
        if (!UserCodes.IsValid(userCode)) throw new ArgumentException("A user code must be 8 symbols of the code alphabet.", nameof(userCode));
        if (ttl <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(ttl));

        var label = InputText.Sanitise(cmd.AgentLabel, AgentLabelMaxLength);
        if (label is null) return;
        var email = InputText.Sanitise(cmd.Email, EmailMaxLength);
        if (email is not null && !Emails.LooksLikeEmail(email)) email = null;

        // The window is measured from the platform's clock, never the agent's: an anonymous caller's
        // `time` is hostile input, so a future stamp is clamped to now (it can only shorten its own window).
        var applies = CommandTime.AppliesOf(cmd.Metadata) ?? now;
        if (applies > now) applies = now;

        var connection = cmd.Connection is { } name && ConnectionName.IsMatch(name) ? name : null;
        var lifetime = cmd.CredentialLifetime == "session" ? "session" : "durable";

        RaiseEvent(new RegistrationRequestedV1(label, email, UserCodes.Normalize(userCode), applies, applies.Add(ttl), cmd.Metadata, connection, lifetime));
    }

    public void Approve(ApproveRegistration cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        Ensure.NotNullOrWhiteSpace(cmd.TenantId, nameof(cmd.TenantId));
        var now = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        if (!IsLivePending(now) || !CodeMatches(cmd.UserCode)) return;
        RaiseEvent(new RegistrationApprovedV1(cmd.TenantId, now, cmd.Metadata));
    }

    public void Deny(DenyRegistration cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        Ensure.NotNullOrWhiteSpace(cmd.TenantId, nameof(cmd.TenantId));
        var now = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        if (!IsLivePending(now) || !CodeMatches(cmd.UserCode)) return;
        var reason = InputText.Sanitise(cmd.Reason, ReasonMaxLength, multiline: true);
        RaiseEvent(new RegistrationDeniedV1(cmd.TenantId, reason, now, cmd.Metadata));
    }

    /// <summary>
    /// The token endpoint exchanged the device code for a key. Refused (no-op) unless approved for THIS
    /// tenant, not yet claimed, with a well-formed SHA-256 hex. The ACCOUNT records the hash first
    /// (idempotent on the hash), THEN this registration is marked claimed — in that order a crash between
    /// the two saves is healed by the redelivery. <paramref name="account"/> is the approver's account,
    /// loaded by the Worker; null (no such account), or one already holding the most keys, leaves the registration approved.
    /// Returns true when the claim was accepted (so the Worker knows to save the account too).
    /// </summary>
    public bool Claim(ClaimRegistration cmd, ManagingAccount? account, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (!Exists || _status != Approved) return false;
        if (!string.Equals(_tenantId, cmd.TenantId, StringComparison.Ordinal)) return false;
        if (!CommandTime.IsSha256Hex(cmd.KeyHash)) return false;
        if (account is null) return false;

        var label = InputText.Sanitise(cmd.KeyLabel, AgentLabelMaxLength) ?? _agentLabel;
        var now = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        if (!account.RecordRegistrationKey(cmd.KeyHash, label, cmd.Metadata, now)) return false;
        RaiseEvent(new RegistrationClaimedV1(cmd.TenantId, label, now, cmd.Metadata));
        return true;
    }

    private bool IsLivePending(DateTime now) => Exists && _status == Pending && now < _expiresAt;

    private bool CodeMatches(string? presented) =>
        UserCodes.IsValid(presented) && string.Equals(UserCodes.Normalize(presented), _userCode, StringComparison.Ordinal);
}
