namespace Domain.Events.ManagingPlatform;

public class LicenseReinstatedV1 : Evento.Event
{
    public string LicenseId { get; }
    public IDictionary<string, string> Metadata { get; }

    public LicenseReinstatedV1(string licenseId, IDictionary<string, string> metadata)
    {
        LicenseId = licenseId;
        Metadata = metadata;
    }
}
