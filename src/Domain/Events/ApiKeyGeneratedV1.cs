namespace Domain.Events;

/// <summary>History, for replay: the account's one key, replacing the last. Nothing raises it since <see cref="ApiKeyGeneratedV2"/>; the key it left is the account's <c>default</c>.</summary>
public class ApiKeyGeneratedV1 : Evento.Event
{
    public string Hash { get; }
    /// <summary>
    /// Who the key was issued to, when an agent claimed it through a registration (its AgentLabel);
    /// empty for a key minted from the account page. Added 2026-09-13 as an OPTIONAL constructor
    /// parameter so events written before it deserialise unchanged (one constructor: the repository's
    /// Newtonsoft deserialiser matches parameters by name and fills a missing one with its default).
    /// </summary>
    public string KeyLabel { get; }
    public IDictionary<string, string> Metadata { get; }

    public ApiKeyGeneratedV1(string hash, IDictionary<string, string> metadata, string? keyLabel = null)
    {
        Hash = hash;
        Metadata = metadata;
        KeyLabel = keyLabel ?? string.Empty;
    }
}
