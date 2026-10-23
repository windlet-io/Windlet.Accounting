namespace Domain.Events.ManagingPlatform;

public class LicenseDeprecatedV1 : Evento.Event
{
    public string LicenseId { get; }
    public IDictionary<string, string> Metadata { get; }

    public LicenseDeprecatedV1(string licenseId, IDictionary<string, string> metadata)
    {
        LicenseId = licenseId;
        Metadata = metadata;
    }
}
