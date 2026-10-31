using System.Text;
using CloudEventData;
using Domain.Commands;
using Evento;
using Microsoft.Extensions.Logging;

namespace Adapter;

/// <summary>
/// The seams the agent self-onboarding lane needs from the host: the registration window, the user-code
/// minter and the platform clock (the ONLY clock the aggregates see: a command's own `time` is input,
/// judged against this). Defaults are production; tests pin them.
/// </summary>
public class WorkerOptions
{
    public TimeSpan RegistrationTtl { get; set; } = TimeSpan.FromMinutes(15);
    public Func<string> MintUserCode { get; set; } = Domain.Services.UserCodes.Mint;
    public Func<DateTime> UtcNow { get; set; } = () => DateTime.UtcNow;
}

public class Worker
{
    private readonly IDomainRepository _domainRepository;
    private readonly ILogger _logger;
    private readonly WorkerOptions _options;
    private readonly SchemaCatalogue? _schemas;

    private readonly Dictionary<string, Func<CloudEventRequest, Command>> _deserializers = CreateDeserializersMapping();

    public Worker(IDomainRepository domainRepository, ILogger logger) : this(domainRepository, new WorkerOptions(), logger) { }

    /// <param name="schemas">The command catalogue every payload is validated against before it is mapped; null validates nothing (a test of the domain alone).</param>
    public Worker(IDomainRepository domainRepository, WorkerOptions options, ILogger logger, SchemaCatalogue? schemas = null)
    {
        _domainRepository = domainRepository;
        _options = options;
        _logger = logger;
        _schemas = schemas;
    }

    /// <summary>
    /// A registration id IS the agent's device code (the secret it exchanges for its key), so it never
    /// reaches a log line: registrations (a person's agent or an administrator's) log as
    /// &lt;Kind&gt;:#&lt;8 hex of SHA-256(id)&gt;.
    /// </summary>
    private static string SafeId(IAggregate aggregate)
    {
        if (aggregate is not (Domain.Aggregates.Registering or Domain.Aggregates.AdminRegistering)) return aggregate.AggregateId;
        var digest = System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(aggregate.AggregateId));
        return $"{aggregate.GetType().Name}:#{Convert.ToHexString(digest)[..8].ToLowerInvariant()}";
    }

    public void Process(CloudEventRequest cloudRequest)
    {
        // A message without a schema or a source is the MESSAGE's fault: refused by name, dead-lettered by the consumer.
        if (cloudRequest.DataSchema is null)
            throw new ArgumentException($"CloudRequest '{cloudRequest.Id}' has no DataSchema: send '<command>/1.0', e.g. 'request-registration/1.0'.");
        if (cloudRequest.Source is null)
            throw new ArgumentException($"CloudRequest '{cloudRequest.Id}' has no Source: send 'accounting'.");

        if (!_deserializers.ContainsKey(cloudRequest.DataSchema.ToString()) &&
            !_deserializers.ContainsKey($"{cloudRequest.DataSchema}{cloudRequest.Source}"))
            throw new Exception(
                $"I can't find a mapper for schema:'{cloudRequest.DataSchema}' source:''{cloudRequest.Source}''");

        // Who sent it is the edge's, on every command and declared by no schema: lifted into the command's metadata (spec#149).
        var sender = Sender.Lift(cloudRequest);

        // A payload the schema refuses is the MESSAGE's fault: refused by name, never mapped, dead-lettered by the consumer.
        if (_schemas?.Validate(cloudRequest.DataSchema.ToString(), cloudRequest.Data?.ToString() ?? "null") is { } refusal)
            throw new ArgumentException($"'{cloudRequest.DataSchema}' refused the payload of CloudRequest '{cloudRequest.Id}': {refusal}");

        var command = _deserializers.ContainsKey(cloudRequest.DataSchema.ToString())
            ? _deserializers[cloudRequest.DataSchema.ToString()](cloudRequest)
            : _deserializers[$"{cloudRequest.DataSchema}{cloudRequest.Source}"](cloudRequest);

        if (command == null)
            throw new Exception(
                $"I received CloudRequest Type:'{cloudRequest.Type}' Source:'{cloudRequest.Source}' Schema:'{cloudRequest.DataSchema}' but I was unable to deserialize a Command out of it");
        Sender.Record(command, sender);

        IAggregate? aggregate = null;
        try
        {
            switch (command)
            {
                case OnboardIndividual onboardIndividual:
                    aggregate = Handle(onboardIndividual);
                    break;
                case CreateOrganisation createOrganisation:
                    aggregate = Handle(createOrganisation);
                    break;
                case SetBillingIdentity setBillingIdentity:
                    aggregate = Handle(setBillingIdentity);
                    break;
                case GenerateApiKey generateApiKey:
                    aggregate = Handle(generateApiKey);
                    break;
                case SubmitFeedback submitFeedback:
                    aggregate = Handle(submitFeedback);
                    break;
                case PostSupportReply postSupportReply:
                    aggregate = Handle(postSupportReply);
                    break;
                case RequestRegistration requestRegistration:
                    aggregate = Handle(requestRegistration);
                    break;
                case ApproveRegistration approveRegistration:
                    aggregate = Handle(approveRegistration);
                    break;
                case DenyRegistration denyRegistration:
                    aggregate = Handle(denyRegistration);
                    break;
                case ClaimRegistration claimRegistration:
                    aggregate = Handle(claimRegistration);
                    break;
                case RequestAdminRegistration requestAdminRegistration:
                    aggregate = Handle(requestAdminRegistration);
                    break;
                case ApproveAdminRegistration approveAdminRegistration:
                    aggregate = Handle(approveAdminRegistration);
                    break;
                case DenyAdminRegistration denyAdminRegistration:
                    aggregate = Handle(denyAdminRegistration);
                    break;
                case ClaimAdminRegistration claimAdminRegistration:
                    aggregate = Handle(claimAdminRegistration);
                    break;
                case RevokeAdminKey revokeAdminKey:
                    aggregate = Handle(revokeAdminKey);
                    break;
                case SubmitSupportReply submitSupportReply:
                    aggregate = Handle(submitSupportReply);
                    break;
                case CloseAccount closeAccount:
                    aggregate = Handle(closeAccount);
                    break;
                case RevokeApiKey revokeApiKey:
                    aggregate = Handle(revokeApiKey);
                    break;
                case RecordObjectStored recordStored:
                    aggregate = OnAccount(recordStored.Metadata["$correlationId"], nameof(RecordObjectStored), a => a.RecordObjectStored(recordStored, _options.UtcNow()));
                    break;
                case RecordObjectDeleted recordDeleted:
                    aggregate = OnAccount(recordDeleted.Metadata["$correlationId"], nameof(RecordObjectDeleted), a => a.RecordObjectDeleted(recordDeleted, _options.UtcNow()));
                    break;
                case RecordOutputFailure recordFailure:
                    aggregate = OnAccount(recordFailure.Metadata["$correlationId"], nameof(RecordOutputFailure), a => a.RecordOutputFailure(recordFailure, _options.UtcNow()));
                    break;
                case SetPlatformSetting setPlatformSetting:
                    aggregate = Handle(setPlatformSetting);
                    break;
                case SetSetting setSetting:
                    aggregate = OnAccount(setSetting.Metadata["$correlationId"], nameof(SetSetting), a => a.SetSetting(setSetting, _options.UtcNow()));
                    break;
            }

            if (aggregate == null)
                throw new Exception(
                    $"Received CloudRequest Type:'{cloudRequest.Type}' Source:'{cloudRequest.Source}' Schema:'{cloudRequest.DataSchema}' but I can't find an available handler for it");
        }
        finally
        {
            if (aggregate != null && aggregate.UncommitedEvents().Any())
            {
                var uncommittedEventsList = aggregate.UncommitedEvents().ToList();
                _domainRepository.Save(aggregate);

                var error = new StringBuilder();
                foreach (var uncommittedEvent in uncommittedEventsList)
                {
                    _logger.LogInformation(
                        $"Handled '{cloudRequest.Type}' AggregateId:'{SafeId(aggregate)}' [0]Resulted event:'{uncommittedEvent.GetType()}'");

                    if (uncommittedEvent.GetType().ToString().EndsWith("FailedV1"))
                    {
                        error.Append(HandleFailedEvent(uncommittedEvent, command));
                    }
                }

                if (error.Length > 0)
                {
                    throw new Exception(error.ToString());
                }
            }
            else
                _logger.LogInformation(
                    $"Handled CloudRequest Type:'{cloudRequest.Type}' Source:'{cloudRequest.Source}' Schema:'{cloudRequest.DataSchema}' with no events to save");
        }
    }

    private string HandleFailedEvent(Event failedEvent, Command command)
    {
        var errMessage = string.Empty;
        var errForLogging = string.Empty;
        if (failedEvent.GetType().ToString().EndsWith("FailedV1"))
        {
            errMessage = !failedEvent.Metadata.ContainsKey("error")
                ? $"Error while processing a '{command.Metadata["source"]}' (no error message has been set in command metadata)"
                : $"Error while processing a '{command.Metadata["source"]}' contracting: {failedEvent.Metadata["error"]}";
            errForLogging = failedEvent.Metadata.ContainsKey("error") ? failedEvent.Metadata["error"] : "undefined";
        }

        var errStack = !failedEvent.Metadata.ContainsKey("error-stack")
            ? string.Empty
            : $"StackTrace: {failedEvent.Metadata["error-stack"]}";
        var err = $"{errMessage} - {errStack}";
        var correlationId = failedEvent.Metadata.ContainsKey("$correlationId")
            ? failedEvent.Metadata["$correlationId"]
            : "undefined";

        var msgToLog = $"CorrelationId:'{correlationId}';{errForLogging}";
        _logger.LogError(msgToLog);
        return err;
    }

    private static Dictionary<string, Func<CloudEventRequest, Command>> CreateDeserializersMapping()
    {
        var mappers = AppDomain.CurrentDomain.GetAssemblies().SelectMany(t => t.GetTypes())
            .Where(t => t.IsClass
                && !t.IsAbstract
                && t.Namespace is not null
                && t.Namespace.Contains("Adapter.Mappers",
                StringComparison.Ordinal))
            .ToList();
        var deserialisers = new Dictionary<string, Func<CloudEventRequest, Command>>();
        foreach (var mapper in mappers)
        {
            var instance = Activator.CreateInstance(mapper);
            var schemaField = mapper?.GetProperty("Schema")?.GetValue(instance)?.ToString();
            var methodInfo = mapper!.GetMethod("Map");
            // A mapper's refusal is thrown as it was made, naming the field: not wrapped by the reflection that called it.
            Command func(CloudEventRequest request)
            {
                try
                {
                    return (Command)methodInfo!.Invoke(instance, new object[] { request })!;
                }
                catch (System.Reflection.TargetInvocationException e) when (e.InnerException is not null)
                {
                    System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e.InnerException).Throw();
                    throw;
                }
            }
            deserialisers.Add(schemaField!, func);
        }
        return deserialisers;
    }

    // ── The account (ManagingAccount): a person's or an organisation's ──────────

    private IAggregate Handle(OnboardIndividual command)
    {
        var aggregate = TryGet<Domain.Aggregates.ManagingAccount>(command.Metadata["$correlationId"]) ?? Domain.Aggregates.ManagingAccount.Create();
        aggregate.OnboardIndividual(command, _options.UtcNow());
        return aggregate;
    }

    /// <summary>Opens the organisation's account under the id the edge minted. An account already holding the id (a redelivery, or a person's) adds nothing: the aggregate refuses, logged here as "no events".</summary>
    private IAggregate Handle(CreateOrganisation command)
    {
        var aggregate = TryGet<Domain.Aggregates.ManagingAccount>(command.Metadata["$correlationId"]) ?? Domain.Aggregates.ManagingAccount.Create();
        aggregate.OnboardOrganisation(command, _options.UtcNow());
        return aggregate;
    }

    private IAggregate? Handle(SubmitFeedback command)
    {
        var aggregate = _domainRepository.GetById<Domain.Aggregates.ManagingAccount>(command.Metadata["$correlationId"]);
        aggregate.SubmitFeedback(command);
        return aggregate;
    }

    private IAggregate? Handle(PostSupportReply command)
    {
        var aggregate = _domainRepository.GetById<Domain.Aggregates.ManagingAccount>(command.Metadata["$correlationId"]);
        aggregate.PostSupportReply(command);
        return aggregate;
    }

    private IAggregate? OnAccount(string accountId, string command, Action<Domain.Aggregates.ManagingAccount> decide)
    {
        var aggregate = TryGet<Domain.Aggregates.ManagingAccount>(accountId);
        if (aggregate is null)
        {
            _logger.LogInformation("{Command} for an unknown account — ignored", command);
            return NoOp();
        }
        decide(aggregate);
        return aggregate;
    }

    /// <summary>An administrator's own answer: the same stream and the same "no account → DLQ" as PostSupportReply (a human is waiting on it).</summary>
    private IAggregate? Handle(SubmitSupportReply command)
    {
        var aggregate = _domainRepository.GetById<Domain.Aggregates.ManagingAccount>(command.Metadata["$correlationId"]);
        aggregate.SubmitSupportReply(command);
        return aggregate;
    }

    /// <summary>An unknown account is logged and ACKed: the page shows no billing identity and the person sets it again once their account exists.</summary>
    private IAggregate? Handle(SetBillingIdentity command)
    {
        var aggregate = TryGet<Domain.Aggregates.ManagingAccount>(command.Metadata["$correlationId"]);
        if (aggregate is null)
        {
            _logger.LogInformation("SetBillingIdentity for an unknown account — ignored");
            return NoOp();
        }
        aggregate.SetBillingIdentity(command, _options.UtcNow());
        return aggregate;
    }

    private IAggregate? Handle(GenerateApiKey command)
    {
        var aggregate = TryGet<Domain.Aggregates.ManagingAccount>(command.Metadata["$correlationId"]);
        if (aggregate is null)
        {
            _logger.LogInformation("GenerateApiKey for an unknown account — ignored");
            return NoOp();
        }
        aggregate.GenerateApiKey(command, _options.UtcNow());
        return aggregate;
    }

    private IAggregate? Handle(RevokeApiKey command)
    {
        var aggregate = TryGet<Domain.Aggregates.ManagingAccount>(command.Metadata["$correlationId"]);
        if (aggregate is null)
        {
            _logger.LogInformation("RevokeApiKey for an unknown account — ignored");
            return NoOp();
        }
        aggregate.RevokeApiKey(command, _options.UtcNow());
        return aggregate;
    }

    /// <summary>
    /// Closing is for good: an unknown account, or one already closed, is logged and ACKed; a replay could not do better.
    /// </summary>
    private IAggregate? Handle(CloseAccount command)
    {
        var aggregate = TryGet<Domain.Aggregates.ManagingAccount>(command.Metadata["$correlationId"]);
        if (aggregate is null)
        {
            _logger.LogInformation("CloseAccount for an unknown account — ignored");
            return NoOp();
        }
        aggregate.CloseAccount(command, _options.UtcNow());
        return aggregate;
    }

    // ── Agent self-onboarding (Registering) ──────────────────────────────────
    // Every business no-op (wrong code, expired, already claimed, unknown registration) is logged and
    // ACKed: never a failure event, never a DLQ entry (a late click is not domain history).

    private IAggregate Handle(RequestRegistration command)
    {
        var aggregate = TryGet<Domain.Aggregates.Registering>(command.Metadata["$correlationId"]) ?? Domain.Aggregates.Registering.Create();
        aggregate.Request(command, _options.MintUserCode(), _options.RegistrationTtl, _options.UtcNow());
        return aggregate;
    }

    private IAggregate? Handle(ApproveRegistration command)
    {
        var aggregate = TryGet<Domain.Aggregates.Registering>(command.Metadata["$correlationId"]);
        if (aggregate is null)
        {
            _logger.LogInformation("ApproveRegistration for an unknown registration — ignored");
            return NoOp();
        }
        aggregate.Approve(command, _options.UtcNow());
        return aggregate;
    }

    private IAggregate? Handle(DenyRegistration command)
    {
        var aggregate = TryGet<Domain.Aggregates.Registering>(command.Metadata["$correlationId"]);
        if (aggregate is null)
        {
            _logger.LogInformation("DenyRegistration for an unknown registration — ignored");
            return NoOp();
        }
        aggregate.Deny(command, _options.UtcNow());
        return aggregate;
    }

    /// <summary>
    /// Two aggregates: the registration's own handler records the hash on the ACCOUNT first (idempotent on
    /// the hash), then marks itself claimed. The account is saved HERE, before the registration is saved by
    /// the caller: in that order a crash between the two saves is healed by the redelivery (the account
    /// step is a no-op, the registration step completes). The reverse would leave a claimed registration
    /// whose key never landed.
    /// </summary>
    private IAggregate? Handle(ClaimRegistration command)
    {
        var registration = TryGet<Domain.Aggregates.Registering>(command.Metadata["$correlationId"]);
        if (registration is null)
        {
            _logger.LogInformation("ClaimRegistration for an unknown registration — ignored");
            return NoOp();
        }
        var account = TryGet<Domain.Aggregates.ManagingAccount>(command.TenantId);
        if (account is null)
            _logger.LogError("ClaimRegistration for {Registration}: tenant account not found — the key hash cannot be recorded; the registration stays approved", SafeId(registration));
        registration.Claim(command, account, _options.UtcNow());
        if (account is not null && account.UncommitedEvents().Any())
        {
            _domainRepository.Save(account);
            _logger.LogInformation("Handled '{Type}' AggregateId:'{TenantId}' [0]Resulted event:'{Event}'",
                command.Metadata["command-type"], account.AggregateId, nameof(Domain.Events.ApiKeyGeneratedV1));
        }
        return registration;
    }

    // ── An administrator's agent (AdminRegistering / Administering): the same life as a person's agent, the approver an
    // administrator, the key on the administrator's own stream. The same silent no-ops, logged and ACKed.

    private IAggregate Handle(RequestAdminRegistration command)
    {
        var aggregate = TryGet<Domain.Aggregates.AdminRegistering>(command.Metadata["$correlationId"]) ?? Domain.Aggregates.AdminRegistering.Create();
        aggregate.Request(command, _options.MintUserCode(), _options.RegistrationTtl, _options.UtcNow());
        return aggregate;
    }

    private IAggregate? Handle(ApproveAdminRegistration command)
    {
        var aggregate = TryGet<Domain.Aggregates.AdminRegistering>(command.Metadata["$correlationId"]);
        if (aggregate is null)
        {
            _logger.LogInformation("ApproveAdminRegistration for an unknown registration — ignored");
            return NoOp();
        }
        aggregate.Approve(command, _options.UtcNow());
        return aggregate;
    }

    private IAggregate? Handle(DenyAdminRegistration command)
    {
        var aggregate = TryGet<Domain.Aggregates.AdminRegistering>(command.Metadata["$correlationId"]);
        if (aggregate is null)
        {
            _logger.LogInformation("DenyAdminRegistration for an unknown registration — ignored");
            return NoOp();
        }
        aggregate.Deny(command, _options.UtcNow());
        return aggregate;
    }

    /// <summary>
    /// Two aggregates, in the order of <see cref="Handle(ClaimRegistration)"/>: the ADMINISTRATOR records the key hash
    /// (idempotent on the hash) and is saved HERE, then the registration marked claimed is saved by the caller; a crash
    /// between the two saves is healed by the redelivery. The administrator's stream is born here when it is their first
    /// key: the roster of administrators is the identity provider's, not ours.
    /// </summary>
    private IAggregate? Handle(ClaimAdminRegistration command)
    {
        var registration = TryGet<Domain.Aggregates.AdminRegistering>(command.Metadata["$correlationId"]);
        if (registration is null)
        {
            _logger.LogInformation("ClaimAdminRegistration for an unknown registration — ignored");
            return NoOp();
        }
        var now = _options.UtcNow();
        registration.Claim(command, now);
        if (!registration.UncommitedEvents().Any()) return registration;

        var administrator = TryGet<Domain.Aggregates.Administering>(command.AdminId) ?? Domain.Aggregates.Administering.Create();
        administrator.RecordKey(command.AdminId, command.KeyHash, command.KeyLabel, command.AdminEmail, command.Metadata, now);
        if (administrator.UncommitedEvents().Any())
        {
            _domainRepository.Save(administrator);
            _logger.LogInformation("Handled '{Type}' AggregateId:'{AdminId}' [0]Resulted event:'{Event}'",
                command.Metadata["command-type"], administrator.AggregateId, nameof(Domain.Events.AdminKeyIssuedV1));
        }
        return registration;
    }

    private IAggregate? Handle(RevokeAdminKey command)
    {
        var aggregate = TryGet<Domain.Aggregates.Administering>(command.Metadata["$correlationId"]);
        if (aggregate is null)
        {
            _logger.LogInformation("RevokeAdminKey for an administrator who holds no key — ignored");
            return NoOp();
        }
        aggregate.Revoke(command, _options.UtcNow());
        return aggregate;
    }

    // ── The platform's settings (ConfiguringPlatform): an administrator's, one stream for the platform ──────────

    private IAggregate Handle(SetPlatformSetting command)
    {
        var aggregate = TryGet<Domain.Aggregates.ConfiguringPlatform>(command.Metadata["$correlationId"]) ?? Domain.Aggregates.ConfiguringPlatform.Create();
        aggregate.Set(command, _options.UtcNow());
        return aggregate;
    }

    private T? TryGet<T>(string id) where T : class, IAggregate, new()
    {
        try
        {
            return _domainRepository.GetById<T>(id);
        }
        catch (AggregateNotFoundException)
        {
            return null;
        }
    }

    /// <summary>An aggregate with nothing to save, so Process ACKs the message instead of throwing "no handler".</summary>
    private static IAggregate NoOp() => Domain.Aggregates.Registering.Create();
}
