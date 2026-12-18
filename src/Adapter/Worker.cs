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
    /// <summary>The mail provider; null while the platform has no sending key, and an invitation's email then waits, unrecorded.</summary>
    public Domain.Services.IEmailDelivery? Email { get; set; }
    /// <summary>The payment provider; null while the platform has no key for it, and a refund then waits for an administrator to ask again.</summary>
    public Domain.Services.IPaymentProvider? Payments { get; set; }
    /// <summary>What encrypts a person's model key; null while the platform has no encryption key, and such a command then records nothing (logged).</summary>
    public Domain.Services.IEncryptionService? Encryption { get; set; }
    /// <summary>The site an email links to.</summary>
    public string SiteUrl { get; set; } = "https://windlet.io";
    /// <summary>When the provider may be tried again: the host keeps one across the messages, which each get a Worker of their own.</summary>
    public MailPause MailPause { get; set; } = new();
}

/// <summary>
/// Every accounting command waits behind a send in this one consumer: after a failure that decided nothing (slow, down, throttled,
/// refused our key) the next ones are not tried for a while, so a burst cannot hold the queue for its timeouts.
/// </summary>
public sealed class MailPause
{
    public static readonly TimeSpan Length = TimeSpan.FromMinutes(1);
    public DateTime Until { get; set; } = DateTime.MinValue;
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

        // Who sent it is the edge's, on every command and declared by no schema: lifted into the command's metadata (Windlet.Ui#48).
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
                case CreateWorkspace createWorkspace:
                    aggregate = Handle(createWorkspace);
                    break;
                case InviteMember inviteMember:
                    aggregate = OnPeople(inviteMember, (a, now) => a.Invite(inviteMember, now));
                    break;
                case AcceptInvitation acceptInvitation:
                    aggregate = OnPeople(acceptInvitation, (a, now) => a.Accept(acceptInvitation, now));
                    break;
                case DeclineInvitation declineInvitation:
                    aggregate = OnPeople(declineInvitation, (a, now) => a.Decline(declineInvitation, now));
                    break;
                case CancelInvitation cancelInvitation:
                    aggregate = OnPeople(cancelInvitation, (a, now) => a.Cancel(cancelInvitation, now));
                    break;
                case RemoveMember removeMember:
                    aggregate = OnPeople(removeMember, (a, now) => a.Remove(removeMember, now));
                    break;
                case LeaveWorkspace leaveWorkspace:
                    aggregate = Handle(leaveWorkspace);
                    break;
                case HandOverWorkspace handOverWorkspace:
                    aggregate = OnPeople(handOverWorkspace, (a, now) => a.HandOver(handOverWorkspace, now));
                    break;
                case SetMemberRole setMemberRole:
                    aggregate = OnPeople(setMemberRole, (a, now) => a.SetRole(setMemberRole, now));
                    break;
                case ConnectDirectory connectDirectory:
                    aggregate = OnPeople(connectDirectory, (a, now) => a.Connect(connectDirectory, now));
                    break;
                case AdmitMember admitMember:
                    aggregate = OnPeople(admitMember, (a, now) => a.Admit(admitMember, now));
                    break;
                case DisconnectDirectory disconnectDirectory:
                    aggregate = OnPeople(disconnectDirectory, (a, now) => a.Disconnect(disconnectDirectory, now));
                    break;
                case CloseWorkspace closeWorkspace:
                    aggregate = Handle(closeWorkspace);
                    break;
                case SendInvitationEmail sendInvitationEmail:
                    aggregate = Handle(sendInvitationEmail);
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
                case SendSupportReplyEmail sendSupportReplyEmail:
                    aggregate = Handle(sendSupportReplyEmail);
                    break;
                case SendIdleNodeEmail sendIdleNodeEmail:
                    aggregate = Handle(sendIdleNodeEmail);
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
                case SetObjectKeep setKeep:
                    aggregate = OnAccount(setKeep.Metadata["$correlationId"], nameof(SetObjectKeep), a => a.SetObjectKeep(setKeep, _options.UtcNow()));
                    break;
                case AddModelTag addTag:
                    aggregate = OnAccount(addTag.Metadata["$correlationId"], nameof(AddModelTag), a => a.AddModelTag(addTag, _options.UtcNow()));
                    break;
                case RemoveModelTag removeTag:
                    aggregate = OnAccount(removeTag.Metadata["$correlationId"], nameof(RemoveModelTag), a => a.RemoveModelTag(removeTag, _options.UtcNow()));
                    break;
                case SetModelName setName:
                    aggregate = OnAccount(setName.Metadata["$correlationId"], nameof(SetModelName), a => a.SetModelName(setName, _options.UtcNow()));
                    break;
                case RecordOutputFailure recordFailure:
                    aggregate = OnAccount(recordFailure.Metadata["$correlationId"], nameof(RecordOutputFailure), a => a.RecordOutputFailure(recordFailure, _options.UtcNow()));
                    break;
                case SetPlatformSetting setPlatformSetting:
                    aggregate = Handle(setPlatformSetting);
                    break;
                case GrantCash grantCash:
                    aggregate = Handle(grantCash);
                    break;
                case RecordCashBought recordBought:
                    aggregate = OnFunding(recordBought.Metadata["$correlationId"], a => a.RecordBought(recordBought));
                    break;
                case RecordCashTakenBack recordTakenBack:
                    aggregate = OnFunding(recordTakenBack.Metadata["$correlationId"], a => a.RecordTakenBack(recordTakenBack));
                    break;
                case RecordCashRestored recordRestored:
                    aggregate = OnFunding(recordRestored.Metadata["$correlationId"], a => a.RecordRestored(recordRestored));
                    break;
                case DrawCash drawCash:
                    aggregate = OnFunding(drawCash.Metadata["$correlationId"], a => a.Draw(drawCash));
                    break;
                case RefundCash refundCash:
                    aggregate = Handle(refundCash);
                    break;
                case SetSetting setSetting:
                    aggregate = OnAccount(setSetting.Metadata["$correlationId"], nameof(SetSetting), a => a.SetSetting(setSetting, _options.UtcNow()));
                    break;
                case SetModelProviderKey setKey:
                    aggregate = Handle(setKey);
                    break;
                case ClearModelProviderKey clearKey:
                    aggregate = OnAccount(clearKey.Metadata["$correlationId"], nameof(ClearModelProviderKey), a => a.ClearModelProviderKey(clearKey, _options.UtcNow()));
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

    // ── The account (ManagingAccount): a person's or a workspace's ──────────

    private IAggregate Handle(OnboardIndividual command)
    {
        var aggregate = TryGet<Domain.Aggregates.ManagingAccount>(command.Metadata["$correlationId"]) ?? Domain.Aggregates.ManagingAccount.Create();
        aggregate.OnboardIndividual(command, _options.UtcNow());
        return aggregate;
    }

    private IAggregate? Handle(SubmitFeedback command)
    {
        var aggregate = _domainRepository.GetById<Domain.Aggregates.ManagingAccount>(command.Metadata["$correlationId"]);
        aggregate.SubmitFeedback(command);
        return aggregate;
    }

    private IAggregate? Handle(SetModelProviderKey command)
    {
        if (_options.Encryption is not { } encryption)
        {
            _logger.LogWarning("{Command}: no ENCRYPTION_KEY on this host, so the key was not recorded", nameof(SetModelProviderKey));
            return NoOp();
        }
        return OnAccount(command.Metadata["$correlationId"], nameof(SetModelProviderKey), a => a.SetModelProviderKey(command, encryption, _options.UtcNow()));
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

    /// <summary>An administrator's own answer: on the person's stream, and no account → DLQ (a human is waiting on it).</summary>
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

    // ── A workspace (Windlet.Ui#93): the people on Collaborating, the account on ManagingAccount, both under the workspace's id ──

    /// <summary>
    /// Opens the workspace's people, then its account, under ONE id. Never over an account that holds the id without people: the id
    /// is minted by the edge, but a workspace must not become anyone's account by a colliding id. Two aggregates, in the order of
    /// <see cref="Handle(ClaimRegistration)"/>: the people are saved HERE and the account by the caller, so a crash between the
    /// two saves is healed by the redelivery, which finds the people open and opens the account.
    /// </summary>
    private IAggregate Handle(CreateWorkspace command)
    {
        var id = command.Metadata["$correlationId"];
        var people = TryGet<Domain.Aggregates.Collaborating>(id);
        var account = TryGet<Domain.Aggregates.ManagingAccount>(id);
        if (people is null && account is not null)
        {
            _logger.LogError("CreateWorkspace refused: an account already holds the id {Workspace}; a workspace never takes one over", id);
            return NoOp();
        }
        people ??= Domain.Aggregates.Collaborating.Create();
        people.Create(command, _options.UtcNow());
        if (people.AggregateId.Length == 0)
        {
            _logger.LogInformation("CreateWorkspace {Workspace}: not opened (the name, the id or the creator is not usable)", id);
            return NoOp();
        }
        SaveFirst(people, command);
        account ??= Domain.Aggregates.ManagingAccount.Create();
        account.OnboardWorkspace(command, _options.UtcNow());
        return account;
    }

    /// <summary>A person leaves; the last one out closes the workspace, and its account closes with it, as on close-workspace.</summary>
    private IAggregate Handle(LeaveWorkspace command)
    {
        var people = TryGet<Domain.Aggregates.Collaborating>(command.Metadata["$correlationId"]);
        if (people is null)
        {
            _logger.LogInformation("LeaveWorkspace for an unknown workspace — ignored");
            return NoOp();
        }
        people.Leave(command, _options.UtcNow());
        if (!people.UncommitedEvents().OfType<Domain.Events.WorkspaceClosedV1>().Any()) return people;
        return CloseItsAccount(people, new CloseWorkspace
        {
            CorrelationId = command.CorrelationId, TenantId = command.TenantId, ClosedBy = command.MemberId,
            Reason = "the last member left", Metadata = command.Metadata
        });
    }

    /// <summary>The workspace closes, and its account with it in the same act.</summary>
    private IAggregate Handle(CloseWorkspace command)
    {
        var people = TryGet<Domain.Aggregates.Collaborating>(command.Metadata["$correlationId"]);
        if (people is null)
        {
            _logger.LogInformation("CloseWorkspace for an unknown workspace — ignored");
            return NoOp();
        }
        people.Close(command, _options.UtcNow());
        return people.UncommitedEvents().Any() ? CloseItsAccount(people, command) : people;
    }

    /// <summary>
    /// The people decided, and the ACCOUNT is saved first, here, with the people saved by the caller: a crash between the two saves
    /// leaves the people open, so the redelivery decides again, closes them, and finds the account already closed (a no-op). The
    /// other order would leave a closed workspace whose account never closes, because the redelivery's people would raise nothing.
    /// </summary>
    private IAggregate CloseItsAccount(Domain.Aggregates.Collaborating people, CloseWorkspace close)
    {
        var account = TryGet<Domain.Aggregates.ManagingAccount>(close.Metadata["$correlationId"]);
        if (account is null)
        {
            _logger.LogError("Workspace {Workspace} closed with no account to close", close.Metadata["$correlationId"]);
            return people;
        }
        account.CloseWorkspace(close, _options.UtcNow());
        SaveFirst(account, close);
        return people;
    }

    private IAggregate OnPeople(IWorkspaceCommand command, Action<Domain.Aggregates.Collaborating, DateTime> act)
    {
        var people = TryGet<Domain.Aggregates.Collaborating>(command.Metadata["$correlationId"]);
        if (people is null)
        {
            _logger.LogInformation("{Command} for an unknown workspace — ignored", command.GetType().Name);
            return NoOp();
        }
        act(people, _options.UtcNow());
        return people;
    }

    private IAggregate Handle(SendInvitationEmail command)
    {
        var people = TryGet<Domain.Aggregates.Collaborating>(command.Metadata["$correlationId"]);
        if (people is null)
        {
            _logger.LogInformation("SendInvitationEmail for an unknown workspace — ignored");
            return NoOp();
        }
        var now = _options.UtcNow();
        var message = people.EmailFor(command, _options.SiteUrl, now);
        if (message is null)
        {
            _logger.LogInformation("SendInvitationEmail: no email due for this invitation (answered, withdrawn, expired or already sent)");
            return people;
        }
        SendEmail(nameof(SendInvitationEmail), message, now, result => people.RecordInvitationEmail(command, result, now));
        return people;
    }

    /// <summary>
    /// The people of the node's account are emailed that it sits idle (Windlet.Ui#204): a workspace's owner and admins, whom its people's
    /// aggregate knows, or the person of a person's own account. Each email is sent and what came of it recorded on the aggregate
    /// that knows the person, so one already sent is never sent again.
    /// </summary>
    private const string IdleAskedAgain = "market-pm asks again in ten minutes, for two hours from when the stretch was told";

    private IAggregate? Handle(SendIdleNodeEmail command)
    {
        var id = command.Metadata["$correlationId"];
        var now = _options.UtcNow();
        var people = TryGet<Domain.Aggregates.Collaborating>(id);
        if (people is not null)
        {
            var due = people.IdleNodeEmailsFor(command, _options.SiteUrl, now);
            if (due.Count == 0) _logger.LogInformation("SendIdleNodeEmail: no email due in this workspace (already sent or refused, nobody with an address, or it is closed)");
            foreach (var (memberId, message) in due)
                SendEmail(nameof(SendIdleNodeEmail), message, now, result => people.RecordIdleNodeEmail(command, memberId, result, now), IdleAskedAgain);
            return people;
        }
        var account = TryGet<Domain.Aggregates.ManagingAccount>(id);
        if (account is null)
        {
            _logger.LogInformation("SendIdleNodeEmail for an unknown account — ignored");
            return NoOp();
        }
        var own = account.IdleNodeEmailFor(command, _options.SiteUrl, now);
        if (own is null)
        {
            _logger.LogInformation("SendIdleNodeEmail: no email due on this account (already sent or refused, no address, closed, or not a person's)");
            return account;
        }
        SendEmail(nameof(SendIdleNodeEmail), own, now, result => account.RecordIdleNodeEmail(command, result, now), IdleAskedAgain);
        return account;
    }

    private IAggregate? Handle(SendSupportReplyEmail command)
    {
        var account = TryGet<Domain.Aggregates.ManagingAccount>(command.Metadata["$correlationId"]);
        if (account is null)
        {
            _logger.LogInformation("SendSupportReplyEmail for an unknown account — ignored");
            return NoOp();
        }
        var now = _options.UtcNow();
        var message = account.SupportReplyEmailFor(command, _options.SiteUrl, now);
        if (message is null)
        {
            _logger.LogInformation("SendSupportReplyEmail: no email due for this answer (already sent or refused, or the account closed)");
            return account;
        }
        SendEmail(nameof(SendSupportReplyEmail), message, now, result => account.RecordSupportReplyEmail(command, result, now));
        return account;
    }

    /// <summary>
    /// Sends what an aggregate says is due and hands it what came of it. At least once, not exactly once: the provider takes no
    /// idempotency key, so if this process stops (or the save fails) between the provider's acceptance and the event's append,
    /// nothing is recorded and the next alignment sends it again. <paramref name="next"/> says in the log what follows an email not sent:
    /// its process manager asks again at its next alignment, and an idle stretch's (market-pm, Windlet.Ui#204) ten minutes on, for two hours.
    /// </summary>
    private void SendEmail(string command, Domain.Services.EmailMessage message, DateTime now, Action<Domain.Services.EmailDeliveryResult> record, string next = "it is tried again at the next alignment")
    {
        if (_options.Email is null)
        {
            _logger.LogError("{Command}: not sent, the platform has no mail settings (MAILGUN_*); {Next}", command, next);
            return;
        }
        if (now < _options.MailPause.Until)
        {
            _logger.LogInformation("{Command}: not tried, the mail provider failed less than {Pause} ago; {Next}", command, MailPause.Length, next);
            return;
        }
        var result = _options.Email.Send(message);
        record(result);
        if (result.Outcome == Domain.Services.EmailDeliveryOutcome.Transient)
        {
            _options.MailPause.Until = now + MailPause.Length;
            _logger.LogError("{Command}: the mail provider did not decide (HTTP {Status}); {Next}", command, result.StatusCode, next);
        }
    }

    private void SaveFirst(IAggregate aggregate, IWorkspaceCommand command)
    {
        if (!aggregate.UncommitedEvents().Any()) return;
        var events = aggregate.UncommitedEvents().ToList();
        _domainRepository.Save(aggregate);
        foreach (var saved in events)
            _logger.LogInformation("Handled '{Type}' AggregateId:'{AggregateId}' [0]Resulted event:'{Event}'", command.Metadata["command-type"], aggregate.AggregateId, saved.GetType());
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
        if (!registration.Claim(command, account, _options.UtcNow()) && account is not null)
            _logger.LogInformation("ClaimRegistration for {Registration}: no key recorded, and the registration is as it was", SafeId(registration));
        if (account is not null && account.UncommitedEvents().Any())
        {
            _domainRepository.Save(account);
            _logger.LogInformation("Handled '{Type}' AggregateId:'{TenantId}' [0]Resulted event:'{Event}'",
                command.Metadata["command-type"], account.AggregateId, nameof(Domain.Events.ApiKeyGeneratedV2));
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

    // ── An account's cash (Funding, Windlet.Ui#96): on the tenant's id, born with its first fact ──────────

    private IAggregate Handle(GrantCash command)
    {
        var aggregate = TryGet<Domain.Aggregates.Funding>(command.Metadata["$correlationId"]) ?? Domain.Aggregates.Funding.Create();
        aggregate.Grant(command, _options.UtcNow());
        return aggregate;
    }

    private IAggregate OnFunding(string id, Action<Domain.Aggregates.Funding> decide)
    {
        var aggregate = TryGet<Domain.Aggregates.Funding>(id) ?? Domain.Aggregates.Funding.Create();
        decide(aggregate);
        return aggregate;
    }

    /// <summary>The provider is called inside the handler, through the seam: without its settings it is logged, and an administrator asks again once it has them.</summary>
    private IAggregate Handle(RefundCash command)
    {
        var aggregate = TryGet<Domain.Aggregates.Funding>(command.Metadata["$correlationId"]);
        if (aggregate is null)
        {
            _logger.LogInformation("RefundCash for an account that holds no cash — ignored");
            return NoOp();
        }
        if (_options.Payments is null)
        {
            _logger.LogError("RefundCash: not asked, the platform has no payment settings (PAYMENTS_API_KEY)");
            return aggregate;
        }
        aggregate.Refund(command, _options.Payments);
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
