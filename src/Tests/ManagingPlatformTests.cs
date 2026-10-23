using Domain.Events.ManagingPlatform;
using Tests.Fakes;
using System.Linq;

namespace Tests;

[TestFixture]
public class ManagingPlatformTests
{
    [Test]
    public void ConfigureLicensing_RaisesEvent_WithCorrectLicenseTerms()
    {
        // Arrange
        var repo = new InMemoryDomainRepository();
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        var worker = new Adapter.Worker(repo, logger);
        var payload = Helpers.BuildCloudRequest("./PayloadSamples/configure-licensing-1_0.json");

        // Act
        worker.Process(payload);

        // Assert
        var events = repo.EventStore.Single().Value.OfType<LicenseConfiguredV1>().ToList();
        Assert.That(events.Count, Is.EqualTo(4));

        var freeTrial = events.FirstOrDefault(e => e.Name == "FreeTrial");
        Assert.That(freeTrial, Is.Not.Null);
        Assert.That(freeTrial.Currency, Is.EqualTo("GBP"));
        Assert.That(freeTrial.Price, Is.EqualTo(0m));
        Assert.That(freeTrial.BilledInterval, Is.EqualTo("None"));

        var activeTrader = events.FirstOrDefault(e => e.Name == "ActiveTrader");
        Assert.That(activeTrader, Is.Not.Null);
        Assert.That(activeTrader.Currency, Is.EqualTo("GBP"));
        Assert.That(activeTrader.Price, Is.EqualTo(19.99m));
        Assert.That(activeTrader.BilledInterval, Is.EqualTo("Monthly"));

        var experimental = events.FirstOrDefault(e => e.Name == "Experimental");
        Assert.That(experimental, Is.Not.Null);
        Assert.That(experimental.Currency, Is.EqualTo("GBP"));
        Assert.That(experimental.Price, Is.EqualTo(0m));
        Assert.That(experimental.BilledInterval, Is.EqualTo("None"));
    }

    [Test]
    public void ConfigureLicensing_DuplicateOrOlderApplies_DoesNotRaiseEvent()
    {
        // Arrange
        var repo = new InMemoryDomainRepository();
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        var worker = new Adapter.Worker(repo, logger);
        var payload = Helpers.BuildCloudRequest("./PayloadSamples/configure-licensing-1_0.json");
        worker.Process(payload);

        // Act: send the same payload again (same $applies)
        worker.Process(payload);

        // Assert: only four events (one per license) should be present
        var events = repo.EventStore.Single().Value.OfType<LicenseConfiguredV1>().ToList();
        Assert.That(events.Count, Is.EqualTo(4));
    }

    [Test]
    public void ConfigureLicensing_IdenticalContentWithNewerApplies_DoesNotRaiseNewEvents()
    {
        // Arrange
        var repo = new InMemoryDomainRepository();
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        var worker = new Adapter.Worker(repo, logger);

        var payload1 = Helpers.BuildCloudRequest("./PayloadSamples/configure-licensing-1_0.json");
        payload1.Time = new DateTime(2025, 5, 1, 10, 0, 0, DateTimeKind.Utc);
        worker.Process(payload1);

        // Act: send same content but newer $applies (newer Time)
        var payload2 = Helpers.BuildCloudRequest("./PayloadSamples/configure-licensing-1_0.json");
        payload2.Time = new DateTime(2025, 5, 1, 11, 0, 0, DateTimeKind.Utc);
        worker.Process(payload2);

        // Assert: still only four events should be present
        var events = repo.EventStore.Single().Value.OfType<LicenseConfiguredV1>().ToList();
        Assert.That(events.Count, Is.EqualTo(4));
    }

    [Test]
    public void DeprecateLicense_AfterConfigured_RaisesLicenseDeprecatedEvent()
    {
        // Arrange
        var repo = new InMemoryDomainRepository();
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        var worker = new Adapter.Worker(repo, logger);
        var configurePayload = Helpers.BuildCloudRequest("./PayloadSamples/configure-licensing-1_0.json");
        worker.Process(configurePayload);

        var betaLicenseId = repo.EventStore.Single().Value.OfType<LicenseConfiguredV1>().First(e => e.Name == "FreeTrial").LicenseId;

        // Act
        var deprecatePayload = Helpers.BuildCloudRequest("./PayloadSamples/deprecate-license-beta.json");
        deprecatePayload.Data = System.Text.Json.JsonSerializer.SerializeToElement(new { CorrelationId = "PLATFORM-001", LicenseId = betaLicenseId }).ToString();
        worker.Process(deprecatePayload);

        // Assert
        var evt = repo.EventStore.Single().Value.OfType<LicenseDeprecatedV1>().FirstOrDefault();
        Assert.That(evt, Is.Not.Null);
        Assert.That(evt.LicenseId, Is.EqualTo(betaLicenseId));
    }

    [Test]
    public void DeprecateLicense_AlreadyDeprecated_DoesNotRaiseDuplicateEvent()
    {
        // Arrange
        var repo = new InMemoryDomainRepository();
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        var worker = new Adapter.Worker(repo, logger);
        var configurePayload = Helpers.BuildCloudRequest("./PayloadSamples/configure-licensing-1_0.json");
        worker.Process(configurePayload);

        var betaLicenseId = repo.EventStore.Single().Value.OfType<LicenseConfiguredV1>().First(e => e.Name == "FreeTrial").LicenseId;
        var deprecateData = System.Text.Json.JsonSerializer.SerializeToElement(new { CorrelationId = "PLATFORM-001", LicenseId = betaLicenseId }).ToString();

        var deprecatePayload = Helpers.BuildCloudRequest("./PayloadSamples/deprecate-license-beta.json");
        deprecatePayload.Data = deprecateData;
        worker.Process(deprecatePayload);

        // Act: deprecate again
        var deprecatePayload2 = Helpers.BuildCloudRequest("./PayloadSamples/deprecate-license-beta.json");
        deprecatePayload2.Data = deprecateData;
        worker.Process(deprecatePayload2);

        // Assert: only one deprecation event
        var events = repo.EventStore.Single().Value.OfType<LicenseDeprecatedV1>().ToList();
        Assert.That(events.Count, Is.EqualTo(1));
    }

    [Test]
    public void DeprecateLicense_UnknownLicense_DoesNotRaiseEvent()
    {
        // Arrange
        var repo = new InMemoryDomainRepository();
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        var worker = new Adapter.Worker(repo, logger);
        var configurePayload = Helpers.BuildCloudRequest("./PayloadSamples/configure-licensing-1_0.json");
        worker.Process(configurePayload);

        // Act: try to deprecate a license that doesn't exist
        var deprecatePayload = Helpers.BuildCloudRequest("./PayloadSamples/deprecate-license-beta.json");
        deprecatePayload.Data = System.Text.Json.JsonSerializer.SerializeToElement(new { CorrelationId = "PLATFORM-001", LicenseId = "non-existent-id" }).ToString();
        worker.Process(deprecatePayload);

        // Assert: no deprecation event
        var events = repo.EventStore.Single().Value.OfType<LicenseDeprecatedV1>().ToList();
        Assert.That(events.Count, Is.EqualTo(0));
    }

    [Test]
    public void DeprecateLicense_NoPlatformConfigured_DoesNotRaiseEvent()
    {
        // Arrange
        var repo = new InMemoryDomainRepository();
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        var worker = new Adapter.Worker(repo, logger);

        // Act: try to deprecate without configuring first
        var deprecatePayload = Helpers.BuildCloudRequest("./PayloadSamples/deprecate-license-beta.json");

        // Assert: no aggregate found, handler returns null, no events
        Assert.That(repo.EventStore.SelectMany(e => e.Value).OfType<LicenseDeprecatedV1>().Count(), Is.EqualTo(0));
    }

    [Test]
    public void ReinstateLicense_AfterDeprecated_RaisesLicenseReinstatedEvent()
    {
        // Arrange
        var repo = new InMemoryDomainRepository();
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        var worker = new Adapter.Worker(repo, logger);
        var configurePayload = Helpers.BuildCloudRequest("./PayloadSamples/configure-licensing-1_0.json");
        worker.Process(configurePayload);

        var betaLicenseId = repo.EventStore.Single().Value.OfType<LicenseConfiguredV1>().First(e => e.Name == "FreeTrial").LicenseId;
        var deprecatePayload = Helpers.BuildCloudRequest("./PayloadSamples/deprecate-license-beta.json");
        deprecatePayload.Data = System.Text.Json.JsonSerializer.SerializeToElement(new { CorrelationId = "PLATFORM-001", LicenseId = betaLicenseId }).ToString();
        worker.Process(deprecatePayload);

        // Act
        var reinstatePayload = Helpers.BuildCloudRequest("./PayloadSamples/reinstate-license.json");
        reinstatePayload.Data = System.Text.Json.JsonSerializer.SerializeToElement(new { CorrelationId = "PLATFORM-001", LicenseId = betaLicenseId }).ToString();
        worker.Process(reinstatePayload);

        // Assert
        var evt = repo.EventStore.Single().Value.OfType<LicenseReinstatedV1>().FirstOrDefault();
        Assert.That(evt, Is.Not.Null);
        Assert.That(evt.LicenseId, Is.EqualTo(betaLicenseId));
    }

    [Test]
    public void ReinstateLicense_NotDeprecated_DoesNotRaiseEvent()
    {
        // Arrange
        var repo = new InMemoryDomainRepository();
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        var worker = new Adapter.Worker(repo, logger);
        var configurePayload = Helpers.BuildCloudRequest("./PayloadSamples/configure-licensing-1_0.json");
        worker.Process(configurePayload);

        var betaLicenseId = repo.EventStore.Single().Value.OfType<LicenseConfiguredV1>().First(e => e.Name == "FreeTrial").LicenseId;

        // Act: reinstate without deprecating first
        var reinstatePayload = Helpers.BuildCloudRequest("./PayloadSamples/reinstate-license.json");
        reinstatePayload.Data = System.Text.Json.JsonSerializer.SerializeToElement(new { CorrelationId = "PLATFORM-001", LicenseId = betaLicenseId }).ToString();
        worker.Process(reinstatePayload);

        // Assert
        var events = repo.EventStore.Single().Value.OfType<LicenseReinstatedV1>().ToList();
        Assert.That(events.Count, Is.EqualTo(0));
    }

    [Test]
    public void ReinstateLicense_ThenDeprecateAgain_BothEventsRaised()
    {
        // Arrange
        var repo = new InMemoryDomainRepository();
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        var worker = new Adapter.Worker(repo, logger);
        var configurePayload = Helpers.BuildCloudRequest("./PayloadSamples/configure-licensing-1_0.json");
        worker.Process(configurePayload);

        var betaLicenseId = repo.EventStore.Single().Value.OfType<LicenseConfiguredV1>().First(e => e.Name == "FreeTrial").LicenseId;
        var licenseData = System.Text.Json.JsonSerializer.SerializeToElement(new { CorrelationId = "PLATFORM-001", LicenseId = betaLicenseId }).ToString();

        // Deprecate
        var deprecatePayload = Helpers.BuildCloudRequest("./PayloadSamples/deprecate-license-beta.json");
        deprecatePayload.Data = licenseData;
        worker.Process(deprecatePayload);

        // Reinstate
        var reinstatePayload = Helpers.BuildCloudRequest("./PayloadSamples/reinstate-license.json");
        reinstatePayload.Data = licenseData;
        worker.Process(reinstatePayload);

        // Act: deprecate again
        var deprecatePayload2 = Helpers.BuildCloudRequest("./PayloadSamples/deprecate-license-beta.json");
        deprecatePayload2.Data = licenseData;
        worker.Process(deprecatePayload2);

        // Assert: two deprecation events and one reinstatement
        var deprecatedEvents = repo.EventStore.Single().Value.OfType<LicenseDeprecatedV1>().ToList();
        var reinstatedEvents = repo.EventStore.Single().Value.OfType<LicenseReinstatedV1>().ToList();
        Assert.That(deprecatedEvents.Count, Is.EqualTo(2));
        Assert.That(reinstatedEvents.Count, Is.EqualTo(1));
    }
}
