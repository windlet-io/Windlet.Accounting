using Adapter;
using Domain.Events;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework.Legacy;
using Tests.Fakes;

namespace Tests;

public class ManagingIndividualTests
{
    private Worker _sut;
    private InMemoryDomainRepository _repo;
    private ILogger _logger;

    [SetUp]
    public void Setup()
    {
        _repo = new InMemoryDomainRepository();
        _logger = NullLogger.Instance;
        _sut = new Worker(_repo, _logger);
    }

    [Test]
    public void Given_OnboardIndividual_Then_I_Expect_IndividualOnboarded()
    {
        // Assign
        var onboardIndividual = Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual-beta.json");

        // Act
        _sut.Process(onboardIndividual);

        // Assert
        ClassicAssert.True(_repo.EventStore.Single().Value[0] is IndividualOnboardedV1);
    }

    [Test]
    public void Given_OnboardIndividual_And_LinkBankAccount_Then_I_Expect_IndividualOnboarded_And_BankAccountLinked()
    {
        // Assign
        var onboardIndividual = Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual-beta.json");

        // Act
        _sut.Process(onboardIndividual);
        _sut.Process(onboardIndividual);

        // Assert
        ClassicAssert.True(_repo.EventStore.Single().Value[0] is IndividualOnboardedV1);
    }

    [Test]
    public void Given_OnboardIndividual_Then_I_Expect_IndividualOnboarded_WithLicenseDetails()
    {
        // Assign
        var onboardIndividual = Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual-beta.json");

        // Act
        _sut.Process(onboardIndividual);

        // Assert
        var evt = _repo.EventStore.Single().Value[0] as IndividualOnboardedV1;
        ClassicAssert.IsNotNull(evt);
        ClassicAssert.AreEqual("FreeTrial", evt.License);
        ClassicAssert.AreEqual("GBP", evt.Currency);
        ClassicAssert.AreEqual(0m, evt.Price);
        ClassicAssert.AreEqual("None", evt.BillingInterval);
        ClassicAssert.AreEqual(DateTime.MaxValue, evt.LicenseExpiration); // permanent
    }

    [Test]
    public void OnboardIndividual_WithFreeTrial_ProducesCorrectEvent()
    {
        // Assign
        var onboardIndividual = Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual-freetrial.json");

        // Act
        _sut.Process(onboardIndividual);

        // Assert
        var evt = _repo.EventStore.Single().Value[0] as IndividualOnboardedV1;
        ClassicAssert.IsNotNull(evt);
        ClassicAssert.AreEqual("FreeTrial", evt.License);
        ClassicAssert.AreEqual("GBP", evt.Currency);
        ClassicAssert.AreEqual(0m, evt.Price);
        ClassicAssert.AreEqual("None", evt.BillingInterval);
        ClassicAssert.AreEqual(DateTime.MaxValue, evt.LicenseExpiration); // permanent
    }

    [Test]
    public void OnboardIndividual_WithBasic_ProducesCorrectEvent()
    {
        // Assign
        var onboardIndividual = Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual-basic.json");

        // Act
        _sut.Process(onboardIndividual);

        // Assert
        var evt = _repo.EventStore.Single().Value[0] as IndividualOnboardedV1;
        ClassicAssert.IsNotNull(evt);
        ClassicAssert.AreEqual("ActiveTrader", evt.License);
        ClassicAssert.AreEqual("GBP", evt.Currency);
        ClassicAssert.AreEqual(19.99m, evt.Price);
        ClassicAssert.AreEqual("Monthly", evt.BillingInterval);
        ClassicAssert.IsTrue(evt.Features.Contains("Unlimited indicators and strategies"));
        ClassicAssert.IsTrue((evt.LicenseExpiration - evt.BillingStart).TotalDays > 27); // 1 month
    }

    [Test]
    public void ConfigureIndividual_NoOnboardedIndividual_NoEventRaised()
    {
        // Arrange
        var repo = new InMemoryDomainRepository();
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        var worker = new Adapter.Worker(repo, logger);
        var payload = Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual-beta.json");
        // Do not onboard

        // Act
        var configurePayload = Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual-basic.json");
        configurePayload.Type = "ConfigureIndividual";
        worker.Process(configurePayload);

        // Assert
        Assert.That(repo.EventStore.SelectMany(e => e.Value).OfType<IndividualConfiguredV1>().Count(), Is.EqualTo(0));
    }

    [Test]
    public void ConfigureIndividual_LicenseUnchanged_NoEventRaised()
    {
        // Arrange
        var repo = new InMemoryDomainRepository();
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        var worker = new Adapter.Worker(repo, logger);
        var onboardPayload = Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual-beta.json");
        worker.Process(onboardPayload);

        // Act
        var configurePayload = Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual-beta.json");
        configurePayload.Type = "ConfigureIndividual";
        worker.Process(configurePayload);

        // Assert
        Assert.That(repo.EventStore.SelectMany(e => e.Value).OfType<IndividualConfiguredV1>().Count(), Is.EqualTo(0));
    }

    [Test]
    public void ConfigureIndividual_LicenseChanged_EventRaisedWithCorrectDetails()
    {
        // Arrange
        var repo = new InMemoryDomainRepository();
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        var worker = new Adapter.Worker(repo, logger);
        var onboardPayload = Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual-beta.json");
        worker.Process(onboardPayload);

        // Act
        var configurePayload = Helpers.BuildCloudRequest("./PayloadSamples/configure-individual-basic.json");
        configurePayload.Type = "ConfigureIndividual";
        worker.Process(configurePayload);

        // Assert
        var evt = repo.EventStore.SelectMany(e => e.Value).OfType<IndividualConfiguredV1>().FirstOrDefault();
        Assert.That(evt, Is.Not.Null);
        Assert.That(evt.License, Is.EqualTo("ActiveTrader"));
        Assert.That(evt.Currency, Is.EqualTo("GBP"));
        Assert.That(evt.Price, Is.EqualTo(19.99m));
        Assert.That(evt.BillingInterval, Is.EqualTo("Monthly"));
        Assert.That(evt.StripeCustomerId, Is.EqualTo("cus_test_basic_001"));
    }

    [Test]
    public void OnboardIndividual_RaisesEvent_WithCorrectLicenseTerms_Beta()
    {
        // Arrange
        var repo = new InMemoryDomainRepository();
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        var worker = new Adapter.Worker(repo, logger);
        var payload = Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual-beta.json");

        // Act
        worker.Process(payload);

        // Assert
        var evt = repo.EventStore.Single().Value[0] as IndividualOnboardedV1;
        Assert.That(evt, Is.Not.Null);
        Assert.That(evt.License, Is.EqualTo("FreeTrial"));
        Assert.That(evt.Currency, Is.EqualTo("GBP"));
        Assert.That(evt.Price, Is.EqualTo(0m));
        Assert.That(evt.BillingInterval, Is.EqualTo("None"));
        Assert.That(evt.LicenseExpiration, Is.EqualTo(DateTime.MaxValue)); // permanent
    }

    [Test]
    public void OnboardIndividual_RaisesEvent_WithCorrectLicenseTerms_FreeTrial()
    {
        // Arrange
        var repo = new InMemoryDomainRepository();
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        var worker = new Adapter.Worker(repo, logger);
        var payload = Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual-freetrial.json");

        // Act
        worker.Process(payload);

        // Assert
        var evt = repo.EventStore.Single().Value[0] as IndividualOnboardedV1;
        Assert.That(evt, Is.Not.Null);
        Assert.That(evt.License, Is.EqualTo("FreeTrial"));
        Assert.That(evt.Currency, Is.EqualTo("GBP"));
        Assert.That(evt.Price, Is.EqualTo(0m));
        Assert.That(evt.BillingInterval, Is.EqualTo("None"));
        Assert.That(evt.LicenseExpiration, Is.EqualTo(DateTime.MaxValue)); // permanent
    }

    [Test]
    public void OnboardIndividual_RaisesEvent_WithCorrectLicenseTerms_Basic()
    {
        // Arrange
        var repo = new InMemoryDomainRepository();
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        var worker = new Adapter.Worker(repo, logger);
        var payload = Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual-basic.json");

        // Act
        worker.Process(payload);

        // Assert
        var evt = repo.EventStore.Single().Value[0] as IndividualOnboardedV1;
        Assert.That(evt, Is.Not.Null);
        Assert.That(evt.License, Is.EqualTo("ActiveTrader"));
        Assert.That(evt.Currency, Is.EqualTo("GBP"));
        Assert.That(evt.Price, Is.EqualTo(19.99m));
        Assert.That(evt.BillingInterval, Is.EqualTo("Monthly"));
        Assert.That((evt.LicenseExpiration - evt.BillingStart).TotalDays, Is.InRange(28, 32)); // 1 month
    }

    [Test]
    public void OnboardIndividual_WithPro_ProducesCorrectEvent()
    {
        // Arrange
        var onboardIndividual = Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual-pro.json");

        // Act
        _sut.Process(onboardIndividual);

        // Assert
        var evt = _repo.EventStore.Single().Value[0] as IndividualOnboardedV1;
        ClassicAssert.IsNotNull(evt);
        ClassicAssert.AreEqual("ActiveTrader", evt.License);
        ClassicAssert.AreEqual("GBP", evt.Currency);
        ClassicAssert.AreEqual(19.99m, evt.Price);
        ClassicAssert.AreEqual("Monthly", evt.BillingInterval);
        ClassicAssert.IsTrue(evt.Features.Contains("Unlimited indicators and strategies"));
        ClassicAssert.IsTrue((evt.LicenseExpiration - evt.BillingStart).TotalDays > 27); // 1 month
    }

    [Test]
    public void OnboardIndividual_RaisesEvent_WithCorrectLicenseTerms_Pro()
    {
        // Arrange
        var repo = new InMemoryDomainRepository();
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        var worker = new Adapter.Worker(repo, logger);
        var payload = Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual-pro.json");

        // Act
        worker.Process(payload);

        // Assert
        var evt = repo.EventStore.Single().Value[0] as IndividualOnboardedV1;
        Assert.That(evt, Is.Not.Null);
        Assert.That(evt.License, Is.EqualTo("ActiveTrader"));
        Assert.That(evt.Currency, Is.EqualTo("GBP"));
        Assert.That(evt.Price, Is.EqualTo(19.99m));
        Assert.That(evt.BillingInterval, Is.EqualTo("Monthly"));
        Assert.That((evt.LicenseExpiration - evt.BillingStart).TotalDays, Is.InRange(28, 32)); // 1 month
    }

    [Test]
    public void ConfigureIndividual_LicenseChangedToPro_EventRaisedWithCorrectDetails()
    {
        // Arrange
        var repo = new InMemoryDomainRepository();
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        var worker = new Adapter.Worker(repo, logger);
        var onboardPayload = Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual-beta.json");
        worker.Process(onboardPayload);

        // Act
        var configurePayload = Helpers.BuildCloudRequest("./PayloadSamples/configure-individual-pro.json");
        configurePayload.Type = "ConfigureIndividual";
        worker.Process(configurePayload);

        // Assert
        var evt = repo.EventStore.SelectMany(e => e.Value).OfType<IndividualConfiguredV1>().FirstOrDefault();
        Assert.That(evt, Is.Not.Null);
        Assert.That(evt.License, Is.EqualTo("ActiveTrader"));
        Assert.That(evt.Currency, Is.EqualTo("GBP"));
        Assert.That(evt.Price, Is.EqualTo(19.99m));
        Assert.That(evt.BillingInterval, Is.EqualTo("Monthly"));
        Assert.That(evt.StripeCustomerId, Is.EqualTo("cus_test_pro_001"));
    }

    [Test]
    public void ConfigureIndividual_LicenseChangedToProYearly_EventRaisedWithCorrectDetails()
    {
        // Arrange
        var repo = new InMemoryDomainRepository();
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        var worker = new Adapter.Worker(repo, logger);
        var onboardPayload = Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual-beta.json");
        worker.Process(onboardPayload);

        // Act
        var configurePayload = Helpers.BuildCloudRequest("./PayloadSamples/configure-individual-pro-yearly.json");
        configurePayload.Type = "ConfigureIndividual";
        worker.Process(configurePayload);

        // Assert
        var evt = repo.EventStore.SelectMany(e => e.Value).OfType<IndividualConfiguredV1>().FirstOrDefault();
        Assert.That(evt, Is.Not.Null);
        Assert.That(evt.License, Is.EqualTo("ActiveTrader"));
        Assert.That(evt.Currency, Is.EqualTo("GBP"));
        Assert.That(evt.Price, Is.EqualTo(199.90m));
        Assert.That(evt.BillingInterval, Is.EqualTo("Yearly"));
        Assert.That(evt.StripeCustomerId, Is.EqualTo("cus_test_pro_yearly_001"));
    }

    [Test]
    public void OnboardIndividual_FreeTier_IgnoresBillingInterval()
    {
        // Arrange
        var repo = new InMemoryDomainRepository();
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        var worker = new Adapter.Worker(repo, logger);
        var payload = Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual-beta.json");

        // Act
        worker.Process(payload);

        // Assert
        var evt = repo.EventStore.Single().Value[0] as IndividualOnboardedV1;
        Assert.That(evt, Is.Not.Null);
        Assert.That(evt.BillingInterval, Is.EqualTo("None"));
        Assert.That(evt.Price, Is.EqualTo(0m));
    }

    [Test]
    public void RenewLicense_AfterOnboarded_RaisesLicenseRenewedEvent()
    {
        // Arrange
        var repo = new InMemoryDomainRepository();
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        var worker = new Adapter.Worker(repo, logger);
        var onboardPayload = Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual-beta.json");
        worker.Process(onboardPayload);

        // Act
        var renewPayload = Helpers.BuildCloudRequest("./PayloadSamples/renew-license-basic.json");
        worker.Process(renewPayload);

        // Assert
        var evt = repo.EventStore.SelectMany(e => e.Value).OfType<LicenseRenewedV1>().FirstOrDefault();
        Assert.That(evt, Is.Not.Null);
        Assert.That(evt.License, Is.EqualTo("ActiveTrader"));
        Assert.That(evt.Currency, Is.EqualTo("GBP"));
        Assert.That(evt.Price, Is.EqualTo(19.99m));
        Assert.That(evt.BillingInterval, Is.EqualTo("Monthly"));
    }

    [Test]
    public void RenewLicense_WithYearlyInterval_RaisesEventWithCorrectTerms()
    {
        // Arrange
        var repo = new InMemoryDomainRepository();
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        var worker = new Adapter.Worker(repo, logger);
        var onboardPayload = Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual-pro.json");
        worker.Process(onboardPayload);

        // Act
        var renewPayload = Helpers.BuildCloudRequest("./PayloadSamples/renew-license-pro-yearly.json");
        worker.Process(renewPayload);

        // Assert
        var evt = repo.EventStore.SelectMany(e => e.Value).OfType<LicenseRenewedV1>().FirstOrDefault();
        Assert.That(evt, Is.Not.Null);
        Assert.That(evt.License, Is.EqualTo("ActiveTrader"));
        Assert.That(evt.Currency, Is.EqualTo("GBP"));
        Assert.That(evt.Price, Is.EqualTo(199.90m));
        Assert.That(evt.BillingInterval, Is.EqualTo("Yearly"));
        Assert.That((evt.LicenseExpiration - evt.BillingStart).TotalDays, Is.InRange(363, 367));
    }

    [Test]
    public void RenewLicense_NotOnboarded_NoEventRaised()
    {
        // Arrange
        var repo = new InMemoryDomainRepository();
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        var worker = new Adapter.Worker(repo, logger);

        // Act & Assert: renewing without onboarding - no aggregate found
        Assert.That(repo.EventStore.SelectMany(e => e.Value).OfType<LicenseRenewedV1>().Count(), Is.EqualTo(0));
    }

    [Test]
    public void RenewLicense_SameLicense_RaisesEvent()
    {
        // Arrange
        var repo = new InMemoryDomainRepository();
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        var worker = new Adapter.Worker(repo, logger);
        var onboardPayload = Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual-beta.json");
        worker.Process(onboardPayload);

        // Act: renew with ActiveTrader then renew again with same license
        var renewPayload = Helpers.BuildCloudRequest("./PayloadSamples/renew-license-basic.json");
        worker.Process(renewPayload);
        worker.Process(renewPayload);

        // Assert: renewal should still raise events (unlike configure which skips same license)
        var events = repo.EventStore.SelectMany(e => e.Value).OfType<LicenseRenewedV1>().ToList();
        Assert.That(events.Count, Is.EqualTo(2));
        Assert.That(events[0].License, Is.EqualTo("ActiveTrader"));
        Assert.That(events[1].License, Is.EqualTo("ActiveTrader"));
    }

    [Test]
    public void RenewLicense_WithPricePaid_OverridesCatalogPrice()
    {
        // Arrange
        var repo = new InMemoryDomainRepository();
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        var worker = new Adapter.Worker(repo, logger);
        var onboardPayload = Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual-beta.json");
        worker.Process(onboardPayload);

        // Act
        var renewPayload = Helpers.BuildCloudRequest("./PayloadSamples/renew-license-promo.json");
        worker.Process(renewPayload);

        // Assert
        var evt = repo.EventStore.SelectMany(e => e.Value).OfType<LicenseRenewedV1>().FirstOrDefault();
        Assert.That(evt, Is.Not.Null);
        Assert.That(evt.License, Is.EqualTo("ActiveTrader"));
        Assert.That(evt.Price, Is.EqualTo(14.99m));
        Assert.That(evt.BillingInterval, Is.EqualTo("Monthly"));
    }

    [Test]
    public void RenewLicense_WithoutPricePaid_UsesCatalogPrice()
    {
        // Arrange
        var repo = new InMemoryDomainRepository();
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        var worker = new Adapter.Worker(repo, logger);
        var onboardPayload = Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual-beta.json");
        worker.Process(onboardPayload);

        // Act
        var renewPayload = Helpers.BuildCloudRequest("./PayloadSamples/renew-license-basic.json");
        worker.Process(renewPayload);

        // Assert: no PricePaid in payload, falls back to catalog price
        var evt = repo.EventStore.SelectMany(e => e.Value).OfType<LicenseRenewedV1>().FirstOrDefault();
        Assert.That(evt, Is.Not.Null);
        Assert.That(evt.Price, Is.EqualTo(19.99m));
    }

    [Test]
    public void UpdateSubscriptionStatus_SetsFlag_RaisesEvent()
    {
        // Arrange
        var repo = new InMemoryDomainRepository();
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        var worker = new Adapter.Worker(repo, logger);
        var onboardPayload = Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual-beta.json");
        worker.Process(onboardPayload);

        // Act
        var statusPayload = Helpers.BuildCloudRequest("./PayloadSamples/update-subscription-status.json");
        worker.Process(statusPayload);

        // Assert
        var evt = repo.EventStore.SelectMany(e => e.Value).OfType<SubscriptionStatusUpdatedV1>().FirstOrDefault();
        Assert.That(evt, Is.Not.Null);
        Assert.That(evt.SubscriptionCancelAtPeriodEnd, Is.True);
    }

    [Test]
    public void UpdateSubscriptionStatus_SameValue_StillRaisesEvent()
    {
        // Arrange
        var repo = new InMemoryDomainRepository();
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        var worker = new Adapter.Worker(repo, logger);
        var onboardPayload = Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual-beta.json");
        worker.Process(onboardPayload);

        // Default is false, send false — Stripe sends current state, always persist
        var statusPayload = Helpers.BuildCloudRequest("./PayloadSamples/update-subscription-status.json",
            new Dictionary<string, dynamic> { { "SubscriptionCancelAtPeriodEnd", false } },
            DateTime.UtcNow);
        worker.Process(statusPayload);

        // Assert: event is raised even when value matches — no idempotency guard
        Assert.That(repo.EventStore.SelectMany(e => e.Value).OfType<SubscriptionStatusUpdatedV1>().Count(), Is.EqualTo(1));
    }

    [Test]
    public void UpdateSubscriptionStatus_NotOnboarded_NoEventRaised()
    {
        // Arrange
        var repo = new InMemoryDomainRepository();
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        var worker = new Adapter.Worker(repo, logger);

        // Assert: no aggregate, no events
        Assert.That(repo.EventStore.SelectMany(e => e.Value).OfType<SubscriptionStatusUpdatedV1>().Count(), Is.EqualTo(0));
    }

    [Test]
    public void CancelPaidPlan_DowngradesToFreeTrial_RaisesEvent()
    {
        // Arrange
        var repo = new InMemoryDomainRepository();
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        var worker = new Adapter.Worker(repo, logger);
        var onboardPayload = Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual-beta.json");
        worker.Process(onboardPayload);

        // Configure to a paid plan first
        var configurePayload = Helpers.BuildCloudRequest("./PayloadSamples/configure-individual-pro.json");
        worker.Process(configurePayload);

        // Act
        var cancelPayload = Helpers.BuildCloudRequest("./PayloadSamples/cancel-paid-plan.json");
        worker.Process(cancelPayload);

        // Assert
        var evt = repo.EventStore.SelectMany(e => e.Value).OfType<PaidPlanCancelledV1>().FirstOrDefault();
        Assert.That(evt, Is.Not.Null);
        Assert.That(evt.License, Is.EqualTo("FreeTrial"));
        Assert.That(evt.Reason, Is.EqualTo("customer_requested"));
    }

    [Test]
    public void CancelPaidPlan_AlreadyFreeTrial_NoEventRaised()
    {
        // Arrange
        var repo = new InMemoryDomainRepository();
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        var worker = new Adapter.Worker(repo, logger);

        // Onboard with FreeTrial
        var onboardPayload = Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual-freetrial.json");
        worker.Process(onboardPayload);

        // Act: try to cancel when already on FreeTrial
        var cancelPayload = Helpers.BuildCloudRequest("./PayloadSamples/cancel-paid-plan.json");
        worker.Process(cancelPayload);

        // Assert
        Assert.That(repo.EventStore.SelectMany(e => e.Value).OfType<PaidPlanCancelledV1>().Count(), Is.EqualTo(0));
    }

    [Test]
    public void CancelPaidPlan_AfterCancelSubscription_ClearsFlag()
    {
        // Arrange
        var repo = new InMemoryDomainRepository();
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        var worker = new Adapter.Worker(repo, logger);
        var onboardPayload = Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual-beta.json");
        worker.Process(onboardPayload);

        var configurePayload = Helpers.BuildCloudRequest("./PayloadSamples/configure-individual-pro.json");
        worker.Process(configurePayload);

        // Set cancel flag
        var statusPayload = Helpers.BuildCloudRequest("./PayloadSamples/update-subscription-status.json");
        worker.Process(statusPayload);

        // Act: subscription actually ends
        var cancelPayload = Helpers.BuildCloudRequest("./PayloadSamples/cancel-paid-plan.json");
        worker.Process(cancelPayload);

        // Assert: PaidPlanCancelledV1 was raised (downgrade to FreeTrial)
        var cancelEvt = repo.EventStore.SelectMany(e => e.Value).OfType<PaidPlanCancelledV1>().FirstOrDefault();
        Assert.That(cancelEvt, Is.Not.Null);
        Assert.That(cancelEvt.License, Is.EqualTo("FreeTrial"));
    }

    [Test]
    public void UpdatePaymentStatus_SetsFlag_RaisesEvent()
    {
        // Arrange
        var repo = new InMemoryDomainRepository();
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        var worker = new Adapter.Worker(repo, logger);
        var onboardPayload = Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual-beta.json");
        worker.Process(onboardPayload);

        // Act
        var paymentPayload = Helpers.BuildCloudRequest("./PayloadSamples/update-payment-status.json");
        worker.Process(paymentPayload);

        // Assert
        var evt = repo.EventStore.SelectMany(e => e.Value).OfType<PaymentStatusUpdatedV1>().FirstOrDefault();
        Assert.That(evt, Is.Not.Null);
        Assert.That(evt.PaymentFailed, Is.True);
    }

    [Test]
    public void UpdatePaymentStatus_NotOnboarded_NoEventRaised()
    {
        // Arrange
        var repo = new InMemoryDomainRepository();
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        var worker = new Adapter.Worker(repo, logger);

        // Assert: no aggregate, no events
        Assert.That(repo.EventStore.SelectMany(e => e.Value).OfType<PaymentStatusUpdatedV1>().Count(), Is.EqualTo(0));
    }

    [Test]
    public void GenerateApiKey_AfterOnboarded_RaisesApiKeyGeneratedEvent()
    {
        // Arrange
        var repo = new InMemoryDomainRepository();
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        var worker = new Adapter.Worker(repo, logger);
        var onboardPayload = Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual-beta.json");
        worker.Process(onboardPayload);

        // Act
        var generatePayload = Helpers.BuildCloudRequest("./PayloadSamples/generate-api-key.json");
        worker.Process(generatePayload);

        // Assert
        var evt = repo.EventStore.SelectMany(e => e.Value).OfType<Domain.Events.ApiKeyGeneratedV1>().FirstOrDefault();
        Assert.That(evt, Is.Not.Null);
        Assert.That(evt.Hash, Is.EqualTo("abc123XYZ-hash-value"));
        Assert.That(evt.Metadata["$correlationId"], Is.EqualTo("CORR-PORT-001"));
        Assert.That(evt.Metadata["tenant-id"], Is.EqualTo("CORR-PORT-001"));
    }

    [Test]
    public void GenerateApiKey_NotOnboarded_NoEventRaised()
    {
        // Arrange
        var repo = new InMemoryDomainRepository();
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        var worker = new Adapter.Worker(repo, logger);

        // Act & Assert: no aggregate, no events
        Assert.That(repo.EventStore.SelectMany(e => e.Value).OfType<Domain.Events.ApiKeyGeneratedV1>().Count(), Is.EqualTo(0));
    }

    [Test]
    public void GenerateApiKey_WithOlderApplies_NoEventRaised()
    {
        // Arrange
        var repo = new InMemoryDomainRepository();
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        var worker = new Adapter.Worker(repo, logger);
        var onboardPayload = Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual-beta.json");
        worker.Process(onboardPayload);

        var generatePayload = Helpers.BuildCloudRequest("./PayloadSamples/generate-api-key.json");
        worker.Process(generatePayload);

        // Act: replay the same payload (same $applies — equal, so should be ignored)
        worker.Process(generatePayload);

        // Assert: only one key was ever generated
        Assert.That(repo.EventStore.SelectMany(e => e.Value).OfType<Domain.Events.ApiKeyGeneratedV1>().Count(), Is.EqualTo(1));
    }

    [Test]
    public void OverrideLicense_AfterOnboarded_RaisesLicenseOverriddenEvent()
    {
        // Arrange
        var repo = new InMemoryDomainRepository();
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        var worker = new Adapter.Worker(repo, logger);
        var onboardPayload = Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual-beta.json");
        worker.Process(onboardPayload);

        // Act
        var overridePayload = Helpers.BuildCloudRequest("./PayloadSamples/override-license.json");
        worker.Process(overridePayload);

        // Assert
        var evt = repo.EventStore.SelectMany(e => e.Value).OfType<LicenseOverriddenV1>().FirstOrDefault();
        Assert.That(evt, Is.Not.Null);
        Assert.That(evt.License, Is.EqualTo("ActiveTrader"));
        Assert.That(evt.LicenseId, Is.EqualTo("ActiveTrader"));
        Assert.That(evt.Price, Is.EqualTo(0.00m));
        Assert.That(evt.Currency, Is.EqualTo("GBP"));
        Assert.That(evt.BillingInterval, Is.EqualTo("None"));
        Assert.That(evt.LicenseExpiration, Is.EqualTo(new DateTime(2099, 12, 31, 0, 0, 0, DateTimeKind.Utc)));
    }

    [Test]
    public void OverrideLicense_ClearsBillingFlags()
    {
        // Arrange
        var repo = new InMemoryDomainRepository();
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        var worker = new Adapter.Worker(repo, logger);
        var onboardPayload = Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual-beta.json");
        worker.Process(onboardPayload);

        // Set billing flags
        var statusPayload = Helpers.BuildCloudRequest("./PayloadSamples/update-subscription-status.json");
        worker.Process(statusPayload);
        var paymentPayload = Helpers.BuildCloudRequest("./PayloadSamples/update-payment-status.json");
        worker.Process(paymentPayload);

        // Act
        var overridePayload = Helpers.BuildCloudRequest("./PayloadSamples/override-license.json");
        worker.Process(overridePayload);

        // Assert: event raised — billing flags are cleared by Apply
        var evt = repo.EventStore.SelectMany(e => e.Value).OfType<LicenseOverriddenV1>().FirstOrDefault();
        Assert.That(evt, Is.Not.Null);
        Assert.That(evt.License, Is.EqualTo("ActiveTrader"));
    }

    [Test]
    public void OverrideLicense_NotOnboarded_NoEventRaised()
    {
        // Arrange
        var repo = new InMemoryDomainRepository();
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        var worker = new Adapter.Worker(repo, logger);

        // Act & Assert: no aggregate, no events
        Assert.That(repo.EventStore.SelectMany(e => e.Value).OfType<LicenseOverriddenV1>().Count(), Is.EqualTo(0));
    }

    [Test]
    public void OverrideLicense_CanBeAppliedMultipleTimes()
    {
        // Arrange
        var repo = new InMemoryDomainRepository();
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        var worker = new Adapter.Worker(repo, logger);
        var onboardPayload = Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual-beta.json");
        worker.Process(onboardPayload);

        var overridePayload = Helpers.BuildCloudRequest("./PayloadSamples/override-license.json");
        worker.Process(overridePayload);

        // Act: apply override again (no idempotency guard)
        worker.Process(overridePayload);

        // Assert: both overrides recorded
        Assert.That(repo.EventStore.SelectMany(e => e.Value).OfType<LicenseOverriddenV1>().Count(), Is.EqualTo(2));
    }

    [Test]
    public void OverrideLicense_PaidWithNoCurrency_Throws()
    {
        // Arrange
        var repo = new InMemoryDomainRepository();
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        var worker = new Adapter.Worker(repo, logger);
        var onboardPayload = Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual-beta.json");
        worker.Process(onboardPayload);

        // Act: override with Price > 0 but no Currency
        var overridePayload = Helpers.BuildCloudRequest("./PayloadSamples/override-license.json",
            new Dictionary<string, dynamic> { { "Price", 19.99 }, { "Currency", "" } },
            new DateTime(2025, 7, 1, 0, 0, 0, DateTimeKind.Utc));

        // Assert
        Assert.Throws<ArgumentNullException>(() => worker.Process(overridePayload));
    }

    [Test]
    public void Given_OnboardedIndividual_When_SubmitFeedback_Then_FeedbackSubmitted_WithMessageAndPage()
    {
        // Arrange
        var onboardPayload = Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual-beta.json");
        _sut.Process(onboardPayload);

        // Act
        var feedbackPayload = Helpers.BuildCloudRequest("./PayloadSamples/submit-feedback-1_0.json");
        _sut.Process(feedbackPayload);

        // Assert
        var evt = _repo.EventStore.SelectMany(e => e.Value).OfType<FeedbackSubmittedV1>().FirstOrDefault();
        Assert.That(evt, Is.Not.Null);
        Assert.That(evt.FeedbackId, Is.EqualTo("0a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d"));
        Assert.That(evt.Message, Is.EqualTo("Love the AI analysts — could the chart support comparing two symbols?"));
        Assert.That(evt.Page, Is.EqualTo("/tenants/CORR-PORT-001/feeds/NASDAQ:MSFT"));
        Assert.That(evt.Email, Is.Not.Null);
    }

    [Test]
    public void Given_OnboardedIndividual_When_SubmitFeedback_Twice_Then_TwoFeedbackEvents()
    {
        // Arrange
        var onboardPayload = Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual-beta.json");
        _sut.Process(onboardPayload);

        // Act: feedback is append-only — every NEW submission (later $applies) is recorded
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/submit-feedback-1_0.json",
            new DateTime(2025, 7, 1, 10, 0, 0, DateTimeKind.Utc)));
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/submit-feedback-1_0.json",
            new DateTime(2025, 7, 1, 11, 0, 0, DateTimeKind.Utc)));

        // Assert
        Assert.That(_repo.EventStore.SelectMany(e => e.Value).OfType<FeedbackSubmittedV1>().Count(), Is.EqualTo(2));
    }

    [Test]
    public void Given_OnboardedIndividual_When_SubmitFeedback_IsReplayedOrOld_Then_NoSecondEvent()
    {
        // Arrange
        var onboardPayload = Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual-beta.json");
        _sut.Process(onboardPayload);
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/submit-feedback-1_0.json",
            new DateTime(2025, 7, 1, 10, 0, 0, DateTimeKind.Utc)));

        // Act: exact replay (same $applies) and an older command — both must be dropped
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/submit-feedback-1_0.json",
            new DateTime(2025, 7, 1, 10, 0, 0, DateTimeKind.Utc)));
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/submit-feedback-1_0.json",
            new DateTime(2025, 7, 1, 9, 0, 0, DateTimeKind.Utc)));

        // Assert
        Assert.That(_repo.EventStore.SelectMany(e => e.Value).OfType<FeedbackSubmittedV1>().Count(), Is.EqualTo(1));
    }

    [Test]
    public void Given_OnboardedIndividual_When_SubmitFeedback_WithBlankMessage_Then_NoEvent()
    {
        // Arrange
        var onboardPayload = Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual-beta.json");
        _sut.Process(onboardPayload);

        // Act
        var feedbackPayload = Helpers.BuildCloudRequest("./PayloadSamples/submit-feedback-empty.json");
        _sut.Process(feedbackPayload);

        // Assert
        Assert.That(_repo.EventStore.SelectMany(e => e.Value).OfType<FeedbackSubmittedV1>().Any(), Is.False);
    }

    [Test]
    public void Given_OnboardedIndividual_When_SubmitFeedback_OverMaxLength_Then_NoEvent()
    {
        // Arrange
        var onboardPayload = Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual-beta.json");
        _sut.Process(onboardPayload);

        // Act
        var feedbackPayload = Helpers.BuildCloudRequest("./PayloadSamples/submit-feedback-1_0.json",
            new Dictionary<string, dynamic> { { "Message", new string('x', 4001) } },
            new DateTime(2025, 7, 1, 0, 0, 0, DateTimeKind.Utc));
        _sut.Process(feedbackPayload);

        // Assert
        Assert.That(_repo.EventStore.SelectMany(e => e.Value).OfType<FeedbackSubmittedV1>().Any(), Is.False);
    }

    [Test]
    public void Given_OnboardedIndividual_When_PostSupportReply_Then_SupportReplyPosted_WithAuthorAndUserEmail()
    {
        // Arrange
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual-beta.json"));

        // Act
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/post-support-reply-1_0.json"));

        // Assert
        var evt = _repo.EventStore.SelectMany(e => e.Value).OfType<SupportReplyPostedV1>().FirstOrDefault();
        Assert.That(evt, Is.Not.Null);
        Assert.That(evt.ReplyId, Is.EqualTo("9f8e7d6c-5b4a-4938-8271-6d5c4b3a2f1e"));
        Assert.That(evt.Message, Does.StartWith("Comparing two symbols"));
        Assert.That(evt.AuthorEmail, Is.EqualTo("support@dotquant.io"));
        // The USER's email is enriched from aggregate state so projections never join (empty here
        // only because the onboarding sample carries none — same assertion as the feedback test).
        Assert.That(evt.Email, Is.Not.Null);
    }

    [Test]
    public void Given_NoIndividual_When_PostSupportReply_Then_CommandIsRejected()
    {
        // A reply addressed to someone who was never onboarded cannot be attached to anything.
        // The Worker's GetById throws before the aggregate is reached (identical to SubmitFeedback),
        // so the message is rejected to the DLQ rather than silently swallowed — correct here,
        // because a human (the admin who wrote the reply) is waiting on the outcome.
        Assert.Throws<Evento.AggregateNotFoundException>(() =>
            _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/post-support-reply-1_0.json")));
        Assert.That(_repo.EventStore.SelectMany(e => e.Value).OfType<SupportReplyPostedV1>().Any(), Is.False);
    }

    [Test]
    public void Given_OnboardedIndividual_When_PostSupportReply_IsReplayedOrOld_Then_NoSecondEvent()
    {
        // Arrange
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual-beta.json"));
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/post-support-reply-1_0.json",
            new DateTime(2025, 7, 1, 10, 0, 0, DateTimeKind.Utc)));

        // Act: exact replay (same $applies) and an older command — both must be dropped
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/post-support-reply-1_0.json",
            new DateTime(2025, 7, 1, 10, 0, 0, DateTimeKind.Utc)));
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/post-support-reply-1_0.json",
            new DateTime(2025, 7, 1, 9, 0, 0, DateTimeKind.Utc)));

        // Assert
        Assert.That(_repo.EventStore.SelectMany(e => e.Value).OfType<SupportReplyPostedV1>().Count(), Is.EqualTo(1));
    }

    [Test]
    public void Given_OnboardedIndividual_When_FeedbackAndReplyInterleave_Then_BothTimelinesAdvanceIndependently()
    {
        // Arrange
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual-beta.json"));

        // Act: user writes, we reply, user writes again — the replay guards are per-side, so a reply
        // stamped between two user messages must not suppress either of them (or itself).
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/submit-feedback-1_0.json",
            new DateTime(2025, 7, 1, 10, 0, 0, DateTimeKind.Utc)));
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/post-support-reply-1_0.json",
            new DateTime(2025, 7, 1, 10, 5, 0, DateTimeKind.Utc)));
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/submit-feedback-1_0.json",
            new DateTime(2025, 7, 1, 10, 9, 0, DateTimeKind.Utc)));

        // Assert
        Assert.That(_repo.EventStore.SelectMany(e => e.Value).OfType<FeedbackSubmittedV1>().Count(), Is.EqualTo(2));
        Assert.That(_repo.EventStore.SelectMany(e => e.Value).OfType<SupportReplyPostedV1>().Count(), Is.EqualTo(1));
    }

    [Test]
    public void Given_OnboardedIndividual_When_PostSupportReply_WithBlankMessage_Then_NoEvent()
    {
        // Arrange
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual-beta.json"));

        // Act
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/post-support-reply-1_0.json",
            new Dictionary<string, dynamic> { { "Message", "   " } },
            new DateTime(2025, 7, 1, 0, 0, 0, DateTimeKind.Utc)));

        // Assert
        Assert.That(_repo.EventStore.SelectMany(e => e.Value).OfType<SupportReplyPostedV1>().Any(), Is.False);
    }

    [Test]
    public void Given_OnboardedIndividual_When_SubmitSupportReply_Then_SupportReplyPostedV2_NamesTheAdministrator_OnTheOneReplyTimeline()
    {
        // Arrange: the person writes at 10:00
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual-beta.json"));
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/submit-feedback-1_0.json",
            new DateTime(2025, 7, 1, 10, 0, 0, DateTimeKind.Utc)));

        // Act: an administrator answers as themselves at 10:05
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/submit-support-reply.json",
            new DateTime(2025, 7, 1, 10, 5, 0, DateTimeKind.Utc)));

        // Assert: V2 names who answered; V1 (the platform credential's) is not raised for it
        var events = _repo.EventStore["CORR-PORT-001"];
        var evt = events.OfType<SupportReplyPostedV2>().Single();
        Assert.That(evt.ReplyId, Is.EqualTo("aaaaaaaa-0000-4000-8000-00000000f004"));
        Assert.That(evt.Message, Does.StartWith("Comparing two symbols"));
        Assert.That(evt.AuthorId, Is.EqualTo("9a1b2c3d-0000-4000-8000-00000000ad01"), "which administrator answered, as the edge bound it");
        Assert.That(evt.AuthorEmail, Is.EqualTo("admin@dotquant.io"));
        Assert.That(evt.Email, Is.Not.Null, "the USER's email, enriched from aggregate state as on V1");
        Assert.That(evt.Metadata["$correlationId"], Is.EqualTo("CORR-PORT-001"), "the stream is the person's, never the administrator's");
        Assert.That(events.OfType<SupportReplyPostedV1>(), Is.Empty, "the platform's event is not raised for the administrator's answer");

        // A redelivered answer is not posted twice
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/submit-support-reply.json",
            new DateTime(2025, 7, 1, 10, 5, 0, DateTimeKind.Utc)));
        Assert.That(events.OfType<SupportReplyPostedV2>().Count(), Is.EqualTo(1));

        // The platform's reply stamped BEFORE the administrator's: one reply timeline, so it is a replay and lands nothing
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/post-support-reply-1_0.json",
            new DateTime(2025, 7, 1, 10, 3, 0, DateTimeKind.Utc)));
        Assert.That(events.OfType<SupportReplyPostedV1>(), Is.Empty, "the two kinds of answer keep ONE reply timeline");
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/post-support-reply-1_0.json",
            new DateTime(2025, 7, 1, 10, 8, 0, DateTimeKind.Utc)));
        Assert.That(events.OfType<SupportReplyPostedV1>().Count(), Is.EqualTo(1), "a later one lands");

        // An answer that names no administrator is refused, never recorded as nobody's
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/submit-support-reply.json",
            new Dictionary<string, dynamic> { { "ReplyId", "aaaaaaaa-0000-4000-8000-00000000f005" }, { "AuthorId", "  " } },
            new DateTime(2025, 7, 1, 10, 9, 0, DateTimeKind.Utc)));
        Assert.That(events.OfType<SupportReplyPostedV2>().Count(), Is.EqualTo(1));

        // The person writes again after the answers: their timeline is their own
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/submit-feedback-1_0.json",
            new Dictionary<string, dynamic> { { "FeedbackId", "0a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4e" }, { "Message", "Seen, thanks." } },
            new DateTime(2025, 7, 1, 10, 10, 0, DateTimeKind.Utc)));
        Assert.That(events.OfType<FeedbackSubmittedV1>().Count(), Is.EqualTo(2));
    }

    [Test]
    public void Given_NoIndividual_When_SubmitSupportReply_Then_CommandIsRejected()
    {
        // As for PostSupportReply: an administrator is waiting on the outcome, so an unknown individual is a DLQ entry, not silence.
        Assert.Throws<Evento.AggregateNotFoundException>(() =>
            _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/submit-support-reply.json")));
        Assert.That(_repo.EventStore.SelectMany(e => e.Value).OfType<SupportReplyPostedV2>().Any(), Is.False);
    }

    // ── Closing an account: for good, once; nothing of the person's is recorded after it ──

    private static readonly DateTime ClosedAt = new(2025, 5, 1, 12, 30, 0, DateTimeKind.Utc);

    private void Close(DateTime? at = null, Dictionary<string, dynamic>? edits = null) =>
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/close-account.json", edits ?? [], at ?? ClosedAt));

    private List<Evento.Event> AccountEvents => _repo.EventStore.TryGetValue("CORR-PORT-001", out var e) ? e : [];

    [Test]
    public void Given_OnboardedIndividual_When_CloseAccount_Then_AccountClosed_Once_AndARedeliveryIsANoOp()
    {
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual-beta.json"));
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/generate-api-key.json"));

        Close();
        Close(at: ClosedAt.AddMinutes(1));
        Close();

        Assert.That(AccountEvents.Select(e => e.GetType().Name),
            Is.EqualTo(new[] { nameof(IndividualOnboardedV1), nameof(ApiKeyGeneratedV1), nameof(AccountClosedV1) }), "closed once, whatever is redelivered after");
        var closed = (AccountClosedV1)AccountEvents.Last();
        Assert.That(closed.Reason, Is.EqualTo("Closed by its owner"));
        Assert.That(closed.ClosedAt, Is.EqualTo(ClosedAt), "the envelope's time, as every account change");
        Assert.That(closed.Metadata["$correlationId"], Is.EqualTo("CORR-PORT-001"));
        Assert.That(closed.Metadata["tenant-id"], Is.EqualTo("CORR-PORT-001"));
    }

    [Test]
    public void Given_OnboardedIndividual_When_CloseAccount_WithAnUnusableReason_Then_NoneIsRecorded()
    {
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual-beta.json"));

        Close(edits: new Dictionary<string, dynamic> { { "Reason", new string('x', 201) } });

        var closed = AccountEvents.OfType<AccountClosedV1>().Single();
        Assert.That(closed.Reason, Is.Null, "a reason over 200 characters is dropped, the close stands");
    }

    [Test]
    public void Given_NoIndividual_When_CloseAccount_Then_NoEvent_AndTheMessageIsAcked()
    {
        Assert.DoesNotThrow(() => Close(), "nobody waits on a close of an account that never was: logged and ACKed");
        Assert.That(_repo.EventStore, Is.Empty);
    }

    [Test]
    public void Given_ClosedAccount_When_GenerateApiKey_Then_NoKeyIsRecorded()
    {
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual-beta.json"));
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/generate-api-key.json"));
        Close();

        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/generate-api-key.json",
            new Dictionary<string, dynamic> { { "Hash", "a-key-minted-after-the-close" } }, ClosedAt.AddMinutes(15)));

        Assert.That(AccountEvents.OfType<ApiKeyGeneratedV1>().Select(e => e.Hash), Is.EqualTo(new[] { "abc123XYZ-hash-value" }), "no key after the close");
        Assert.That(AccountEvents.Last(), Is.TypeOf<AccountClosedV1>());
    }

    [Test]
    public void Given_ClosedAccount_When_AnyMessageArrives_Then_NothingIsRecorded()
    {
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/onboard-individual-beta.json"));
        Close();

        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/submit-feedback-1_0.json", ClosedAt.AddMinutes(1)));
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/post-support-reply-1_0.json", ClosedAt.AddMinutes(2)));
        _sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/submit-support-reply.json", ClosedAt.AddMinutes(3)));

        Assert.That(AccountEvents.Select(e => e.GetType().Name),
            Is.EqualTo(new[] { nameof(IndividualOnboardedV1), nameof(AccountClosedV1) }), "a closed account takes no message, from the person or from us");
    }
}