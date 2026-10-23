using Domain.Commands;
using Domain.Events;
using Domain.Services;
using Evento;

namespace Domain.Aggregates;

/// <summary>
/// An administrator's agent registering for an admin key: the same life as a person's agent (<see cref="Registering"/>) —
/// requested with a code, approved or denied by an administrator who was shown the code, claimed once for a key — but the
/// approver is an ADMINISTRATOR (the admin identity provider's id), never an account, and the key lands on the
/// administrator's own stream (<see cref="Administering"/>). Stream key = the registration id. Every guard is a silent
/// no-op; the key hash never lives here.
/// </summary>
public class AdminRegistering : AggregateBase
{
    private const string Pending = "pending";
    private const string Approved = "approved";
    private const string Denied = "denied";
    private const string Claimed = "claimed";
    private const int AgentLabelMaxLength = Registering.AgentLabelMaxLength;
    private const int EmailMaxLength = 256;
    private const int ReasonMaxLength = 500;

    private string _id = string.Empty;
    public override string AggregateId => _id;

    private string _status = string.Empty;
    private string _userCode = string.Empty;
    private string _agentLabel = string.Empty;
    private DateTime _expiresAt;
    private string? _adminId;
    private bool Exists => _id.Length > 0;

    public AdminRegistering()
    {
        RegisterTransition<AdminRegistrationRequestedV1>(Apply);
        RegisterTransition<AdminRegistrationApprovedV1>(Apply);
        RegisterTransition<AdminRegistrationDeniedV1>(Apply);
        RegisterTransition<AdminRegistrationClaimedV1>(Apply);
    }

    public static AdminRegistering Create() => new();

    private void Apply(AdminRegistrationRequestedV1 evt)
    {
        _id = evt.Metadata["$correlationId"];
        _status = Pending;
        _agentLabel = evt.AgentLabel;
        _userCode = evt.UserCode;
        _expiresAt = evt.ExpiresAt;
    }

    private void Apply(AdminRegistrationApprovedV1 evt)
    {
        _status = Approved;
        _adminId = evt.AdminId;
    }

    private void Apply(AdminRegistrationDeniedV1 evt)
    {
        _status = Denied;
        _adminId = evt.AdminId;
    }

    private void Apply(AdminRegistrationClaimedV1 evt)
    {
        _status = Claimed;
    }

    /// <summary>
    /// Mints the pending registration. <paramref name="userCode"/> and <paramref name="now"/> come from the Worker's
    /// seams (so tests are deterministic); <paramref name="ttl"/> is the platform's window.
    /// </summary>
    public void Request(RequestAdminRegistration cmd, string userCode, TimeSpan ttl, DateTime now)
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

        // The window is measured from the platform's clock: a future stamp is clamped (it can only shorten its own window).
        var applies = CommandTime.AppliesOf(cmd.Metadata) ?? now;
        if (applies > now) applies = now;

        RaiseEvent(new AdminRegistrationRequestedV1(label, UserCodes.Normalize(userCode), applies, applies.Add(ttl), cmd.Metadata));
    }

    public void Approve(ApproveAdminRegistration cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        Ensure.NotNullOrWhiteSpace(cmd.AdminId, nameof(cmd.AdminId));
        // The window is the platform clock's: a decision stamped inside it but delivered after it is late, whatever its stamp says.
        if (!IsLivePending(utcNow) || !CodeMatches(cmd.UserCode)) return;
        var now = Stamped(cmd.Metadata, utcNow);
        var email = InputText.Sanitise(cmd.AdminEmail, EmailMaxLength);
        RaiseEvent(new AdminRegistrationApprovedV1(cmd.AdminId, email, now, cmd.Metadata));
    }

    public void Deny(DenyAdminRegistration cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        Ensure.NotNullOrWhiteSpace(cmd.AdminId, nameof(cmd.AdminId));
        if (!IsLivePending(utcNow) || !CodeMatches(cmd.UserCode)) return;
        var now = Stamped(cmd.Metadata, utcNow);
        var reason = InputText.Sanitise(cmd.Reason, ReasonMaxLength, multiline: true);
        RaiseEvent(new AdminRegistrationDeniedV1(cmd.AdminId, reason, now, cmd.Metadata));
    }

    /// <summary>
    /// The token endpoint exchanged the approved request for a key. Refused (no-op) unless approved for THIS
    /// administrator, not yet claimed, with a well-formed SHA-256 hex. The hash itself goes on the administrator's
    /// stream (<see cref="Administering.RecordKey"/>, called by the Worker, which saves it first).
    /// </summary>
    public void Claim(ClaimAdminRegistration cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (!Exists || _status != Approved) return;
        if (!string.Equals(_adminId, cmd.AdminId, StringComparison.Ordinal)) return;
        if (!CommandTime.IsSha256Hex(cmd.KeyHash)) return;

        var label = InputText.Sanitise(cmd.KeyLabel, AgentLabelMaxLength) ?? _agentLabel;
        var now = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        RaiseEvent(new AdminRegistrationClaimedV1(cmd.AdminId, label, now, cmd.Metadata));
    }

    private bool IsLivePending(DateTime now) => Exists && _status == Pending && now < _expiresAt;

    /// <summary>The moment the decision records: the command's own stamp, as Registering records it; the window is judged by the platform clock above.</summary>
    private static DateTime Stamped(IDictionary<string, string> metadata, DateTime utcNow) => CommandTime.AppliesOf(metadata) ?? utcNow;

    private bool CodeMatches(string? presented) =>
        UserCodes.IsValid(presented) && string.Equals(UserCodes.Normalize(presented), _userCode, StringComparison.Ordinal);
}
