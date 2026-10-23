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
            Console.Title = "Accounting";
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
            var hostName = "*";
            if (args.Length > 0) hostName = args[0];
            IConfiguration configuration = BuildConfig();

            return Microsoft.Extensions.Hosting.Host.CreateDefaultBuilder(args)
                .ConfigureLogging(logging =>
                {
                    logging.ClearProviders();
                    logging.AddSimpleConsole(options =>
                    {
                        options.SingleLine = true;
                        options.TimestampFormat = "yyyy-MM-dd HH:mm:ss ";
                    });
                    logging.AddFilter("Microsoft.*", LogLevel.Error);
                    logging.AddFilter("System.Net.Http.*", LogLevel.Error);
                })
                .ConfigureServices((hostContext, services) =>
                {
                    var settings = configuration.Get<Settings>();
                    services.AddSingleton(settings);
                    services.AddSingleton(configuration);
                    services.AddSingleton<Application>();
                    // A model provider's key is stored encrypted (2026-09-28). No ENCRYPTION_KEY = no encryption service:
                    // the Worker logs and drops set-model-provider-key, and the host still starts for everything else.
                    if (!string.IsNullOrWhiteSpace(settings.EncryptionKey))
                        services.AddSingleton<Domain.Services.IEncryptionService>(new AesGcmEncryption(settings.EncryptionKey));
                    var factory = new ConnectionFactory() { Uri = new Uri(settings.BUS_LINK) };
                    services.AddSingleton<IConnectionFactory>(factory);
                    //services.AddSingleton<IDomainRepositoryProvider, DomainRepositoryProvider>();
                    services.AddHostedService(e => e.GetRequiredService<Application>());
                });
        }

        private static IConfigurationRoot BuildConfig()
        {
            var env = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") ?? "dev";
            var builder = new ConfigurationBuilder()
                .SetBasePath(Directory.GetCurrentDirectory())
                .AddJsonFile("appsettings.json", optional: true, reloadOnChange: false)
                .AddJsonFile($"appsettings.{env}.json", optional: true, reloadOnChange: false)
                .AddEnvironmentVariables();
            return builder.Build();
        }
    }
}