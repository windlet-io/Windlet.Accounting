using Adapter;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;

namespace Host
{
    internal class Program
    {
        static async Task Main(string[] args)
        {
            Console.Title = "Windlet.Accounting";
            using var host = CreateHostBuilder(args).Build();
            var logger = host.Services.GetRequiredService<ILogger<Program>>();
            try
            {
                await host.RunAsync();
            }
            catch (Exception e)
            {
                logger.LogError(e, "Stopped program because of exception ");
                throw;
            }
        }

        public static IHostBuilder CreateHostBuilder(string[] args)
        {
            IConfiguration configuration = BuildConfig();

            return Microsoft.Extensions.Hosting.Host.CreateDefaultBuilder(args)
                .ConfigureLogging(logging =>
                {
                    logging.ClearProviders();
                    logging.AddSimpleConsole(options =>
                    {
                        options.SingleLine = true;
                        options.TimestampFormat = "yyyy-MM-dd HH:mm:ss ";
                        options.IncludeScopes = true;
                    });
                    logging.AddShippedLogs();
                    logging.AddFilter("Microsoft.*", LogLevel.Error);
                    logging.AddFilter("System.Net.Http.*", LogLevel.Error);
                })
                .ConfigureServices((hostContext, services) =>
                {
                    var settings = configuration.Get<Settings>() ?? new Settings();
                    services.AddSingleton(settings);
                    services.AddSingleton(configuration);
                    // The mail provider: only with its key; without it an invitation's email is logged as not sent.
                    if (!string.IsNullOrWhiteSpace(settings.MailgunApiKey))
                        services.AddSingleton<Domain.Services.IEmailDelivery>(sp => new MailgunEmailDelivery(
                            new HttpClient { Timeout = TimeSpan.FromSeconds(10) },
                            new MailgunOptions(settings.MailgunBaseUrl, settings.MailgunDomain, settings.MailgunFrom, settings.MailgunApiKey),
                            sp.GetRequiredService<ILogger<MailgunEmailDelivery>>()));
                    // The payment provider: only with its key; without it a refund is logged as not asked. A development host never holds a live key.
                    if (!string.IsNullOrWhiteSpace(settings.PaymentsApiKey))
                    {
                        if (hostContext.HostingEnvironment.IsDevelopment() && !settings.PaymentsApiKey.Contains("_test_", StringComparison.Ordinal))
                            throw new InvalidOperationException("PAYMENTS_API_KEY: a development host takes a test-mode key alone.");
                        services.AddSingleton<Domain.Services.IPaymentProvider>(sp => new StripePaymentProvider(new Stripe.StripeClient(settings.PaymentsApiKey), sp.GetRequiredService<ILogger<StripePaymentProvider>>()));
                    }
                    // What encrypts a person's model key: only with its key; without it such a key is logged as not recorded.
                    if (!string.IsNullOrWhiteSpace(settings.EncryptionKey))
                        services.AddSingleton<Domain.Services.IEncryptionService>(new AesGcmEncryption(settings.EncryptionKey));
                    services.AddSingleton<Application>();
                    var factory = new ConnectionFactory() { Uri = new Uri(settings.BUS_LINK) };
                    services.AddSingleton<IConnectionFactory>(factory);
                    services.AddHostedService(e => e.GetRequiredService<Application>());
                });
        }

        /// <summary>appsettings.json, then appsettings.{environment}.json (Development ships the placeholders), then the environment, which wins.</summary>
        private static IConfigurationRoot BuildConfig()
        {
            var env = Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT") ?? Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") ?? "Development";
            var builder = new ConfigurationBuilder()
                .SetBasePath(Directory.GetCurrentDirectory())
                .AddJsonFile("appsettings.json", optional: true, reloadOnChange: false)
                .AddJsonFile($"appsettings.{env}.json", optional: true, reloadOnChange: false)
                .AddEnvironmentVariables();
            return builder.Build();
        }
    }
}
