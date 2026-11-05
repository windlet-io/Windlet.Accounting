using System.Text.RegularExpressions;
using Domain.Commands;
using Domain.Events;
using Domain.Services;
using Evento;

namespace Domain.Aggregates;

/// <summary>
/// The platform's settings (behavioralstate/spec#148): one stream, the platform's id, born with the first setting an
/// administrator sets. Each setting is its own timeline: a value it already holds, or a command stamped at or before that
/// setting's last change, appends nothing. What a setting means, its type and its bounds are the edge's catalogue, which
/// refuses in words first; here an unusable name or value is a silent no-op.
/// </summary>
public partial class ConfiguringPlatform : AggregateBase
{
    public const int NameMaxLength = 64;
    public const int ValueMaxLength = 65536;

    private string _id = string.Empty;
    public override string AggregateId => _id;

    private readonly Dictionary<string, (string Value, DateTime SetAt)> _settings = new(StringComparer.Ordinal);

    public ConfiguringPlatform()
    {
        RegisterTransition<PlatformSettingSetV1>(Apply);
    }

    public static ConfiguringPlatform Create() => new();

    private void Apply(PlatformSettingSetV1 evt)
    {
        _id = evt.Metadata["$correlationId"];
        _settings[evt.Name] = (evt.Value, evt.SetAt);
    }

    public void Set(SetPlatformSetting cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        Ensure.NotNullOrWhiteSpace(cmd.CorrelationId, nameof(cmd.CorrelationId));
        if (cmd.Name is not { Length: <= NameMaxLength } || !SettingName().IsMatch(cmd.Name)) return;
        var value = InputText.Sanitise(cmd.Value, ValueMaxLength)?.Trim();
        // Who set it is the sender the Worker recorded (spec#149): a setting nobody set is no fact.
        if (string.IsNullOrEmpty(value) || !cmd.Metadata.TryGetValue("sender-id", out var setBy) || string.IsNullOrWhiteSpace(setBy)) return;
        var at = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        if (_settings.TryGetValue(cmd.Name, out var held) && (at <= held.SetAt || string.Equals(held.Value, value, StringComparison.Ordinal))) return;
        RaiseEvent(new PlatformSettingSetV1(cmd.Name, value, at, cmd.Metadata));
    }

    [GeneratedRegex(@"^[a-z][a-z0-9_]*(\.[a-z][a-z0-9_]*)+\z")]
    private static partial Regex SettingName();

    /// <summary>A setting's name: dotted lowercase words, as every catalogue names one, the account's settings included.</summary>
    public static bool IsSettingName(string name) => SettingName().IsMatch(name);
}
