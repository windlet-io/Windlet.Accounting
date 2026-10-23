using Domain.Commands;
using Domain.Events;
using Domain.Services;
using Evento;

namespace Domain.Aggregates;

/// <summary>
/// An administrator's key: the stream is the administrator's id (the admin identity provider's), born with the first key an
/// approved registration is claimed for. One key per administrator — a new one replaces the last, as an account's does — and
/// a revoked one opens nothing. The roster of administrators is the identity provider's, not ours: this records only what
/// they hold.
/// </summary>
public class Administering : AggregateBase
{
    private const int EmailMaxLength = 256;

    private string _id = string.Empty;
    public override string AggregateId => _id;

    private string? _keyHash;
    /// <summary>When the key last changed: a command stamped at or before it is a redelivery or an out-of-order replay, and changes nothing.</summary>
    private DateTime _changedAt;
    private bool Exists => _id.Length > 0;

    public Administering()
    {
        RegisterTransition<AdminKeyIssuedV1>(Apply);
        RegisterTransition<AdminKeyRevokedV1>(Apply);
    }

    public static Administering Create() => new();

    private void Apply(AdminKeyIssuedV1 evt)
    {
        _id = evt.Metadata["$correlationId"];
        _keyHash = evt.Hash;
        _changedAt = evt.IssuedAt;
    }

    private void Apply(AdminKeyRevokedV1 evt)
    {
        _keyHash = null;
        _changedAt = evt.RevokedAt;
    }

    /// <summary>The key a claimed registration issued. Idempotent on the hash, so a redelivered claim never re-records it.</summary>
    public void RecordKey(string adminId, string keyHash, string keyLabel, string? email, IDictionary<string, string> claimMetadata, DateTime utcNow)
    {
        Ensure.NotNull(claimMetadata, nameof(claimMetadata));
        Ensure.NotNullOrWhiteSpace(adminId, nameof(adminId));
        if (!CommandTime.IsSha256Hex(keyHash)) return;
        if (string.Equals(_keyHash, keyHash, StringComparison.Ordinal)) return;
        var at = CommandTime.AppliesOf(claimMetadata) ?? utcNow;
        // A claim redelivered after a revocation, or an older claim after a newer one, would put a dead or an old key back.
        if (Exists && at <= _changedAt) return;
        // The stream is named by the administrator, not by the claim's correlation (which is the registration's).
        var metadata = new Dictionary<string, string>(claimMetadata) { ["$correlationId"] = adminId };
        RaiseEvent(new AdminKeyIssuedV1(
            keyHash,
            InputText.Sanitise(keyLabel, Registering.AgentLabelMaxLength) ?? string.Empty,
            InputText.Sanitise(email, EmailMaxLength),
            at,
            metadata));
    }

    public void Revoke(RevokeAdminKey cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (!Exists || _keyHash is null) return;
        var at = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        // A revocation stamped before the key it would end was issued is a replay: the newer key stands.
        if (at <= _changedAt) return;
        RaiseEvent(new AdminKeyRevokedV1(at, cmd.Metadata));
    }
}
