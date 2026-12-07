# Windlet.Accounting: the rules every change is held to

Windlet.Accounting is the accounts, the agents' registrations and the keys: a component that consumes commands from its
queue and appends events. How a change gets from a requirement to production, for the five Windlet repositories
together, is the workspace's lifecycle,
[`Windlet.Api/SDLC.md`](https://git.dotquant.io/amarcode-studios/Windlet.Api/src/branch/main/SDLC.md); these are the rules of this
repository's own that it holds every change to, and what its reviewer reads with it.

## Design rules

- A command exists only when it has a schema (`src/Adapter/Schemas/<command>/1.0/schema.json`, with `x-source`,
  `x-scope`, and `x-sender: person` where only the signed-in person sends it), a mapper, a handler in the Worker, a
  payload sample and a test. The schema is the API's catalogue entry too: the edge validates and gates on it before the
  command is queued, and the Worker validates against the same catalogue before it maps. The word in the model is
  workspace.
- Who sent a command is its sender, never a field of the schema or the event, only of its metadata: the edge writes `SenderId` and `SenderKind`
  (person, agent, node, admin, system) on every command from the credential, and the Worker lifts them off the payload
  before the schema reads it (`Adapter/Sender.cs`) into the command's metadata, so every event of that command carries
  `sender-id` and `sender-kind` (amarcode-studios/Windlet.Ui#48), and an agent's the key it was sent with, `sender-key` and
  `sender-key-label` (the key's id and label, Windlet.Ui#184); a fact rebuilt for another stream's metadata copies them over.
  A sender the edge never writes (another kind, an id that is no text of 1 to 256 characters, one without the other) is
  refused by the field's name, as a schema refuses.
- Every guard in an aggregate is a silent no-op: the edge refuses in words first, and what reaches the stream that
  cannot apply (a redelivery, an out-of-order replay, an unusable value) is not domain history. A command's `time` is
  its `$applies`, the only clock a change is judged against, with the platform's clock as the fallback the host hands in.
- Facts are events on the account's stream, keyed by the person's sign-in subject or the workspace's
  platform-minted id (an account's `ManagingAccount` and `Funding`, and a workspace's `Collaborating`, share its id, as Sudio's do); an event's constructor
  mirrors its properties name for name, because the store rebuilds it through the constructor, and an event that exists
  on a stream is never changed, only versioned.
- Credentials are hashed at rest and never on a stream in clear; a registration id is a device code and never reaches
  a log line. No secret in any file of the repository: the host reads the environment, and
  `appsettings.Development.json` holds only local placeholders.
- A message is dead-lettered only when the message is at fault (a schema refusal, an unknown command); a host that cannot
  run its own code stops and leaves the message queued (`HostFault`).

## Build

- Domain (the event, the command, the aggregate) → Adapter (the schema, the mapper, the Worker's handler) → Tests (the
  behaviour through the Worker with the in-memory repository, assertions on the events) → README.
- A behavioural change is proven through the Worker: every test drives a CloudEvent sample through the catalogue, the
  mapper and the aggregate, and reads the events the repository stored. A change to the consumer, the store's client or
  an event the Synchroniser folds is proven on the workspace testbed too (`Windlet.Api/TESTBED.md`): the accounts lane.
- A failing count is never reported as passing.

## Logs

- Logs leave the host twice: the console stays one readable line for people (`kubectl logs`, the testbed), and `AddShippedLogs` sends the same lines over OTLP to the log store when `OTEL_EXPORTER_OTLP_ENDPOINT` is set (the IaC sets it, with `OTEL_SERVICE_NAME` and `service.namespace=windlet`); unset, nothing ships. The store's format never touches the console. Lines outlive the pod for 90 days: read them with `get-log-summary` and `list-log-lines`.
- `CommandLogScope` (Adapter) holds the message's correlation id and command type for its whole handling, catches included, so one filter follows a command through the API, the queue and this component. It opens on what the envelope says and never throws; a line about an unreadable payload reads `unknown`, as does an id that does not read as one, because a console prints a scope as it is; an envelope that does not parse has no command to name and opens no scope.
