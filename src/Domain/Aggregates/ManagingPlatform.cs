using Domain.Aggregates.Entities;
using Domain.Commands;
using Domain.Events.ManagingPlatform;
using Domain.Services;
using Evento;
using System.Globalization;
using System.Xml.Linq;

namespace Domain.Aggregates;

public class ManagingPlatform : AggregateBase
{
    public override string AggregateId => _platform?.Id ?? string.Empty;
    private Platform? _platform;

    public ManagingPlatform()
    {
        RegisterTransition<LicenseConfiguredV1>(Apply);
        RegisterTransition<LicenseDeprecatedV1>(Apply);
        RegisterTransition<LicenseReinstatedV1>(Apply);
    }

    public static ManagingPlatform Create()
    {
        return new ManagingPlatform();
    }

    private void Apply(LicenseConfiguredV1 evt)
    {
        if (string.IsNullOrWhiteSpace(evt.Name))
            return; // invalid event
        if (_platform == null)
        {
            var id = evt.Metadata["$correlationId"];
            var applies = DateTime.Parse(evt.Metadata["$applies"], CultureInfo.InvariantCulture);
            _platform = new Platform(id, applies);
        }
        _platform.ApplyLicenseConfigured(evt);
    }

    private void Apply(LicenseDeprecatedV1 evt)
    {
        if (string.IsNullOrWhiteSpace(evt.LicenseId))
            return;
        _platform?.ApplyLicenseDeprecated(evt);
    }

    private void Apply(LicenseReinstatedV1 evt)
    {
        if (string.IsNullOrWhiteSpace(evt.LicenseId))
            return;
        _platform?.ApplyLicenseReinstated(evt);
    }

    public void ConfigureLicensing(ConfigureLicensing cmd)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));

        if (!cmd.Metadata.TryGetValue("$correlationId", out var correlationId) || string.IsNullOrWhiteSpace(correlationId))
            throw new ArgumentException("Missing or empty $correlationId in metadata");
        if (!cmd.Metadata.TryGetValue("$applies", out var strApplies) || string.IsNullOrWhiteSpace(strApplies))
            throw new ArgumentException("Missing or empty $applies in metadata");

        var applies = DateTime.Parse(strApplies, CultureInfo.InvariantCulture);

        // ignore if applied in the command is previous to existing applies
        if (_platform is not null && applies <= _platform.Applies)
            return;

        var terms = LicenseTermsFactory.Create(correlationId);

        foreach (var license in terms)
        {
            if (_platform != null && _platform.Licenses.TryGetValue(license.Name, out var existingTerms) && license.Matches(existingTerms))
                continue;

            RaiseEvent(new LicenseConfiguredV1(
                license.Id,
                license.Name,
                license.Description,
                license.Price,
                license.Currency,
                license.BillingInterval,
                license.Features,
                license.Popular,
                license.Enabled,
                license.Order,
                license.Visible,
                cmd.Metadata
            ));
        }
    }

    public void DeprecateLicense(DeprecateLicense cmd)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        Ensure.NotNullOrWhiteSpace(cmd.LicenseId, nameof(cmd.LicenseId));

        if (_platform == null)
            return;

        if (!_platform.LicenseIds.Contains(cmd.LicenseId))
            return;

        if (_platform.DeprecatedLicenseIds.Contains(cmd.LicenseId))
            return;

        RaiseEvent(new LicenseDeprecatedV1(cmd.LicenseId, cmd.Metadata));
    }

    public void ReinstateLicense(ReinstateLicense cmd)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        Ensure.NotNullOrWhiteSpace(cmd.LicenseId, nameof(cmd.LicenseId));

        if (_platform == null)
            return;

        if (!_platform.DeprecatedLicenseIds.Contains(cmd.LicenseId))
            return;

        RaiseEvent(new LicenseReinstatedV1(cmd.LicenseId, cmd.Metadata));
    }
}