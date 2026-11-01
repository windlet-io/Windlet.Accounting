using System.Text.RegularExpressions;
using Domain.Commands;
using Domain.Events;
using Domain.Services;
using Evento;

namespace Domain.Aggregates;

/// <summary>
/// An account's cash (behavioralstate/spec#203), on the id of the tenant that spends it, a person's or a workspace's, beside its
/// ManagingAccount as Collaborating sits: that stream takes nothing after close, and money can still move after it. Every change of
/// money is one fact, in whole millionths of the menu's currency, each taken once by what it is for, so a redelivery adds nothing.
/// Born with its first fact. The balance is what the facts add up to, and the projector's to add; a decision here reads only which
/// facts it already took. Whether the account is open is the edge's to refuse in words first.
/// </summary>
public partial class Funding : AggregateBase
{
    public const int ReasonMaxLength = 256;
    /// <summary>The most one grant holds, a million in the currency: a mistyped amount is not cash anyone meant to give.</summary>
    public const long MaxGrant = 1_000_000_000_000;

    private string _id = string.Empty;
    public override string AggregateId => _id;

    private readonly HashSet<string> _grants = new(StringComparer.Ordinal);

    public Funding()
    {
        RegisterTransition<CashGrantedV1>(Apply);
    }

    public static Funding Create() => new();

    private void Apply(CashGrantedV1 evt)
    {
        _id = evt.Metadata["$correlationId"];
        _grants.Add(evt.GrantId);
    }

    public void Grant(GrantCash cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        Ensure.NotNullOrWhiteSpace(cmd.TenantId, nameof(cmd.TenantId));
        if (cmd.GrantId is null || !GrantIdShape().IsMatch(cmd.GrantId) || cmd.Amount is <= 0 or > MaxGrant) return;
        var reason = InputText.Sanitise(cmd.Reason, ReasonMaxLength);
        // Who granted it is the sender the Worker recorded (spec#149): cash nobody granted is no fact.
        if (reason is null || !cmd.Metadata.TryGetValue("sender-id", out var by) || string.IsNullOrWhiteSpace(by)) return;
        if (_grants.Contains(cmd.GrantId)) return;
        RaiseEvent(new CashGrantedV1(cmd.GrantId, cmd.Amount, reason, CommandTime.AppliesOf(cmd.Metadata) ?? utcNow, cmd.Metadata));
    }

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._-]{0,63}\z")]
    private static partial Regex GrantIdShape();
}
