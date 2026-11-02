using Adapter;
using CloudEventData;
using Evento;
using Evento.Repository.Grpc;
using Google.Protobuf;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using System.Text;
using System.Text.Json;

namespace Host;

public class Application : IHostedService
{
    private readonly Settings _settings;
    private readonly IConnectionFactory _connectionFactory;
    private IConnection? _connection;
    private AsyncEventingBasicConsumer? _consumer;
    private IChannel? _channel;
    private IDomainRepository? _domainRepository;
    private Worker? _worker;
    private readonly ILogger<Application> _logger;
    /// <summary>The command catalogue shipped beside the binaries: every payload is validated against it before it is mapped.</summary>
    private readonly SchemaCatalogue _schemas = SchemaCatalogue.FromDirectory();
    private CancellationTokenSource? _connectionCts;
    /// <summary>Stops the host on a HostFault: the message stays queued for the restarted host.</summary>
    private readonly IHostApplicationLifetime? _lifetime;
    private readonly Domain.Services.IEmailDelivery? _email;
    private readonly Domain.Services.IEncryptionService? _encryption;
    private readonly MailPause _mailPause = new();
    private readonly Domain.Services.IPaymentProvider? _payments;

    public Application(IConnectionFactory connectionFactory, Settings settings, ILogger<Application> logger, IHostApplicationLifetime? lifetime = null, Domain.Services.IEmailDelivery? email = null, Domain.Services.IPaymentProvider? payments = null, Domain.Services.IEncryptionService? encryption = null)
    {
        _lifetime = lifetime;
        _email = email;
        _payments = payments;
        _encryption = encryption;
        _settings = settings;
        _connectionFactory = connectionFactory;
        _logger = logger;
    }

    private static string BuildSafeLog(string value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        return value.Length <= 8
            ? new string('*', value.Length)
            : string.Concat(value.AsSpan(0, 4), new string('*', value.Length - 8), value.AsSpan(value.Length - 4));
    }

    public async Task StartAsync(CancellationToken token)
    {
        _connectionCts = CancellationTokenSource.CreateLinkedTokenSource(token);
        if (string.IsNullOrWhiteSpace(_settings.QueueName))
        {
            _logger.LogCritical("Settings.QueueName is not set. The application cannot start without a valid queue name.");
            throw new InvalidOperationException("Settings.QueueName is not set. Please check your configuration.");
        }
        try
        {
            while (!_connectionCts.Token.IsCancellationRequested)
            {
                try
                {
                    _connection = await _connectionFactory.CreateConnectionAsync(token);
                    _channel = await _connection.CreateChannelAsync(cancellationToken: token);
                    _logger.LogInformation("Connected to RabbitMQ Host: '{Host}'", BuildSafeLog(_settings.BUS_LINK));
                    _logger.LogInformation("Listening to '{Queue}' queue", _settings.QueueName);
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError("RabbitMQ connection failed: {Message}. Will retry in 5 seconds.", ex.GetBaseException().Message);
                    await Task.Delay(TimeSpan.FromSeconds(5), _connectionCts.Token);
                }
            }
            if (_connectionCts.Token.IsCancellationRequested) return;
            if (_channel is null) return; // never: the loop leaves only cancelled or connected

            var args = new Dictionary<string, object?>
            {
                { "x-dead-letter-exchange", $"dlx-{_settings.QueueName}" },
                { "x-dead-letter-routing-key", _settings.QueueName }
            };
            _logger.LogInformation("Declaring queue '{Queue}' with args: {Args}", _settings.QueueName, string.Join(", ", args.Select(kv => $"{kv.Key}={kv.Value}")));
            await _channel.QueueDeclareAsync(_settings.QueueName, true, false, false, args, cancellationToken: token);

            // Optionally set prefetch count
            try
            {
                await _channel.BasicQosAsync(0, 10, false, token); // 10 is a reasonable default
                _logger.LogInformation("Set channel prefetch count to 10");
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to set prefetch count");
            }

            _consumer = new AsyncEventingBasicConsumer(_channel);
            _consumer.ReceivedAsync += async (model, ea) =>
            {
                _logger.LogInformation("Received message with delivery tag: {DeliveryTag} from queue: {Queue}", ea.DeliveryTag, _settings.QueueName);
                var message = default(CloudEventRequest);
                using var logScope = new CommandLogScope(_logger);
                try
                {
                    var body = ea.Body.ToArray();
                    message = JsonSerializer.Deserialize<CloudEventRequest>(Encoding.UTF8.GetString(body));
                    logScope.Open(message);

                    _domainRepository = new EventStoreDomainRepository(_settings.EventCategory, SharedKurrentDbClient.BuildClient(_settings));
                    _worker = new Worker(_domainRepository,
                        new WorkerOptions { RegistrationTtl = TimeSpan.FromMinutes(Math.Max(1, _settings.RegistrationTtlMinutes)), Email = _email, Payments = _payments, Encryption = _encryption, SiteUrl = _settings.PublicAppUrl, MailPause = _mailPause },
                        _logger, _schemas);
                    if (message != null)
                    {
                        _worker.Process(message);
                        _logger.LogInformation("Processed message from '{Queue}' queue: {Id}", _settings.QueueName,
                            message.Id);
                    }

                    // Acknowledge only if processing succeeds
                    await _channel.BasicAckAsync(ea.DeliveryTag, false, token);
                }
                catch (Exception ex) when (HostFault.Is(ex))
                {
                    // The host cannot run its own code (HostFault): the message is innocent. Leave it unacknowledged and
                    // stop — the broker re-queues it when the connection closes and the restarted host handles it.
                    // Dead-lettered, it would be lost: a dead-lettered message is never replayed.
                    _logger.LogError(ex.GetBaseException(), "Host fault while processing a message — stopping the host; the message stays queued");
                    Environment.ExitCode = 1;
                    _lifetime?.StopApplication();
                }
                catch (Exception ex)
                {
                    await _channel.BasicRejectAsync(ea.DeliveryTag, false, token);
                    _logger.LogError(ex.GetBaseException(), "Failed to process message from '{Queue}' queue: {Id}", _settings.QueueName, message?.Id);
                }
            };

            // Consume messages with manual acknowledgment
            try
            {
                var consumerTag = await _channel.BasicConsumeAsync(_settings.QueueName, false, _consumer, cancellationToken: token);
                _logger.LogInformation("Consumer registered with tag: {ConsumerTag} on queue: {Queue}", consumerTag, _settings.QueueName);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to register consumer on queue: {Queue}", _settings.QueueName);
                throw;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled exception during RabbitMQ consumer setup.");
            throw;
        }
    }

    public async Task StopAsync(CancellationToken token)
    {
        if (_connectionCts != null)
        {
            await _connectionCts.CancelAsync();
            _connectionCts.Dispose();
        }
        if (_connection != null)
        {
            await _connection.CloseAsync(token);
        }
        if (_channel != null)
        {
            _channel.Dispose();
            _channel = null;
        }
    }
}