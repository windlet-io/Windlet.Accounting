using System.Text.RegularExpressions;
using Domain.Commands;
using Domain.Events;
using Domain.Services;
using Evento;

namespace Domain.Aggregates;

/// <summary>
/// An account's cash (Windlet.Ui#96), on the id of the tenant that spends it, a person's or a workspace's, beside its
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
    /// <summary>The most one fact of the provider's moves: no purchase comes near it, and past it the figure is not one anyone paid.</summary>
    public const long MaxAmount = 1_000_000_000_000;
    /// <summary>What the provider counts in: a refund asks for whole ones, so a part never rounds to something else.</summary>
    public const long MillionthsPerCent = 10_000;
    /// <summary>A purchase through the provider's payment page: the one kind until automatic top-up.</summary>
    public const string TopUp = "top-up";
    /// <summary>What an order's metered use draws: the one kind until storage.</summary>
    public const string Compute = "compute";

    private string _id = string.Empty;
    public override string AggregateId => _id;

    private readonly HashSet<string> _grants = new(StringComparer.Ordinal);
    private readonly Dictionary<string, long> _bought = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Reversal> _reversals = new(StringComparer.Ordinal);
    private readonly HashSet<string> _draws = new(StringComparer.Ordinal);

    /// <summary>Cash taken back under a Ref: the payment it reverses, how much, and how much of it came back.</summary>
    private sealed record Reversal(string PaymentRef, long Amount, long Restored);

    public Funding()
    {
        RegisterTransition<CashGrantedV1>(Apply);
        RegisterTransition<CashBoughtV1>(Apply);
        RegisterTransition<CashTakenBackV1>(Apply);
        RegisterTransition<CashRestoredV1>(Apply);
        RegisterTransition<CashDrawnV1>(Apply);
    }

    public static Funding Create() => new();

    private void Apply(CashGrantedV1 evt)
    {
        _id = evt.Metadata["$correlationId"];
        _grants.Add(evt.GrantId);
    }

    private void Apply(CashBoughtV1 evt)
    {
        _id = evt.Metadata["$correlationId"];
        _bought[evt.PaymentRef] = evt.Amount;
    }

    private void Apply(CashTakenBackV1 evt)
    {
        _id = evt.Metadata["$correlationId"];
        _reversals[evt.Ref] = new Reversal(evt.PaymentRef, evt.Amount, 0);
    }

    private void Apply(CashRestoredV1 evt)
    {
        _id = evt.Metadata["$correlationId"];
        _reversals[evt.Ref] = _reversals[evt.Ref] with { Restored = evt.Amount };
    }

    private void Apply(CashDrawnV1 evt)
    {
        _id = evt.Metadata["$correlationId"];
        _draws.Add(evt.Ref);
    }

    /// <summary>A payment the provider confirmed, once per PaymentRef, whether the account is still open or not.</summary>
    public void RecordBought(RecordCashBought cmd)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        Ensure.NotNullOrWhiteSpace(cmd.TenantId, nameof(cmd.TenantId));
        if (!Reference(cmd.PaymentRef) || !Reference(cmd.CustomerRef) || cmd.InvoiceRef is not null && !Reference(cmd.InvoiceRef)) return;
        if (cmd.Amount is <= 0 or > MaxAmount || !Currency().IsMatch(cmd.Currency ?? string.Empty) || cmd.Kind != TopUp || cmd.At <= DateTime.UnixEpoch) return;
        var by = InputText.Sanitise(cmd.BoughtBy, 256);
        if (by is null || _bought.ContainsKey(cmd.PaymentRef)) return;
        RaiseEvent(new CashBoughtV1(cmd.PaymentRef, cmd.Amount, cmd.Currency!, cmd.Kind, cmd.CustomerRef, cmd.InvoiceRef, by, cmd.At, cmd.Metadata));
    }

    /// <summary>
    /// A refund or a dispute's withdrawal, once per Ref. Taken even before its payment is read here, since the provider keeps no order between its
    /// messages, and it can leave the balance negative (Windlet.Ui#96's decision 13).
    /// </summary>
    public void RecordTakenBack(RecordCashTakenBack cmd)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        Ensure.NotNullOrWhiteSpace(cmd.TenantId, nameof(cmd.TenantId));
        if (!Reference(cmd.Ref) || !Reference(cmd.PaymentRef) || cmd.Amount is <= 0 or > MaxAmount || cmd.At <= DateTime.UnixEpoch) return;
        var reason = InputText.Sanitise(cmd.Reason, ReasonMaxLength);
        if (reason is null || _reversals.ContainsKey(cmd.Ref)) return;
        RaiseEvent(new CashTakenBackV1(cmd.Ref, cmd.PaymentRef, cmd.Amount, reason, cmd.At, cmd.Metadata));
    }

    /// <summary>Cash that came back, once, and only what was taken back under that Ref: the edge sends the taking first, so the provider's order cannot lose it.</summary>
    public void RecordRestored(RecordCashRestored cmd)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        Ensure.NotNullOrWhiteSpace(cmd.TenantId, nameof(cmd.TenantId));
        if (!Reference(cmd.Ref) || cmd.Amount <= 0 || cmd.At <= DateTime.UnixEpoch) return;
        var reason = InputText.Sanitise(cmd.Reason, ReasonMaxLength);
        if (reason is null || !_reversals.TryGetValue(cmd.Ref, out var taken) || taken.Restored > 0 || cmd.Amount > taken.Amount) return;
        RaiseEvent(new CashRestoredV1(cmd.Ref, cmd.Amount, reason, cmd.At, cmd.Metadata));
    }

    /// <summary>
    /// What an order cost, once per Ref, whether the account is still open or not: it reads no balance and can leave it below zero (Windlet.Ui#96's
    /// decision 13).
    /// </summary>
    public void Draw(DrawCash cmd)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        Ensure.NotNullOrWhiteSpace(cmd.TenantId, nameof(cmd.TenantId));
        if (!Reference(cmd.Ref) || cmd.Kind != Compute || cmd.Amount is <= 0 or > MaxAmount) return;
        if (!Currency().IsMatch(cmd.Currency ?? string.Empty) || cmd.At <= DateTime.UnixEpoch || _draws.Contains(cmd.Ref)) return;
        RaiseEvent(new CashDrawnV1(cmd.Ref, cmd.Kind, cmd.Amount, cmd.Currency!, cmd.At, cmd.Metadata));
    }

    /// <summary>
    /// Asks the provider to give back what a payment bought, through the seam: only cash this account bought by that payment and still holds of it, so
    /// granted cash is never refunded. It appends nothing: the provider's webhook tells what left.
    /// </summary>
    public void Refund(RefundCash cmd, IPaymentProvider provider)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(provider, nameof(provider));
        var reason = InputText.Sanitise(cmd.Reason, ReasonMaxLength);
        if (reason is null || !Reference(cmd.RefundId) || !_bought.TryGetValue(cmd.PaymentRef ?? string.Empty, out var bought)) return;
        var left = bought - _reversals.Values.Where(r => r.PaymentRef == cmd.PaymentRef).Sum(r => r.Amount - r.Restored);
        if (left <= 0 || cmd.Amount is <= 0 || cmd.Amount > left || cmd.Amount % MillionthsPerCent is not (0 or null)) return;
        provider.Refund(new PaymentRefund(cmd.TenantId, cmd.PaymentRef!, cmd.Amount, cmd.RefundId, reason));
    }

    public void Grant(GrantCash cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        Ensure.NotNullOrWhiteSpace(cmd.TenantId, nameof(cmd.TenantId));
        if (cmd.GrantId is null || !GrantIdShape().IsMatch(cmd.GrantId) || cmd.Amount is <= 0 or > MaxGrant) return;
        var reason = InputText.Sanitise(cmd.Reason, ReasonMaxLength);
        // Who granted it is the sender the Worker recorded (Windlet.Ui#48): cash nobody granted is no fact.
        if (reason is null || !cmd.Metadata.TryGetValue("sender-id", out var by) || string.IsNullOrWhiteSpace(by)) return;
        if (_grants.Contains(cmd.GrantId)) return;
        RaiseEvent(new CashGrantedV1(cmd.GrantId, cmd.Amount, reason, CommandTime.AppliesOf(cmd.Metadata) ?? utcNow, cmd.Metadata));
    }

    private static bool Reference(string? value) => value is not null && ReferenceShape().IsMatch(value);

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._-]{0,63}\z")]
    private static partial Regex GrantIdShape();

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._-]{0,254}\z")]
    private static partial Regex ReferenceShape();

    [GeneratedRegex(@"^[A-Z]{3}\z")]
    private static partial Regex Currency();
}
