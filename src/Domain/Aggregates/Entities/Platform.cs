using Domain.Events.ManagingPlatform;
using Domain.Aggregates.ValueObjects;
using System.Globalization;

namespace Domain.Aggregates.Entities;

public class Platform
{
    public string Id { get; }
    public DateTime Applies { get; private set; }
    private readonly Dictionary<string, LicenseTerms> _licenses = new();
    public IReadOnlyDictionary<string, LicenseTerms> Licenses => _licenses;
    private readonly HashSet<string> _licenseIds = new();
    public IReadOnlySet<string> LicenseIds => _licenseIds;
    private readonly HashSet<string> _deprecatedLicenseIds = new();
    public IReadOnlySet<string> DeprecatedLicenseIds => _deprecatedLicenseIds;

    public Platform(string id, DateTime applies)
    {
        Id = id;
        Applies = applies;
    }

    public void ApplyLicenseConfigured(LicenseConfiguredV1 evt)
    {
        var evtApplies = DateTime.Parse(evt.Metadata["$applies"], CultureInfo.InvariantCulture);
        if (evtApplies > Applies)
        {
            Applies = evtApplies;
        }

        _licenseIds.Add(evt.LicenseId);
        _licenses[evt.Name] = new LicenseTerms(
            evt.LicenseId,
            evt.Name,
            evt.Description,
            evt.Price,
            evt.Currency,
            evt.BilledInterval,
            evt.Features,
            evt.Popular,
            evt.Enabled,
            evt.Order,
            evt.Visible
        );
    }

    public void ApplyLicenseDeprecated(LicenseDeprecatedV1 evt)
    {
        _deprecatedLicenseIds.Add(evt.LicenseId);
    }

    public void ApplyLicenseReinstated(LicenseReinstatedV1 evt)
    {
        _deprecatedLicenseIds.Remove(evt.LicenseId);
    }
}