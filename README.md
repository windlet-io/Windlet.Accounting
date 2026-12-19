# Windlet.Accounting

The accounting component of **Windlet**, the platform of Amarcode-Studios that sells GPU workloads by the second
(amarcode-studios/Windlet.Ui#2): who holds an account, what their invoice names, which agent key opens it, and when it closed.
An identity is a **person** or a **workspace** (Windlet.Ui#93): a person's account is keyed by their sign-in's subject, a
workspace is a tenant of its own, keyed by an id the platform mints, opened by its name alone, with the person who created it
as its owner and the people they invite beside it. The word in the model is workspace; a screen may label it otherwise. Windlet
bills by usage, from the market's events, so nothing of a plan lives here.

Started on 2026-10-23 from a copy of DotQuant's accounting component and carved to what Windlet keeps: an Evento
event-sourced domain behind a RabbitMQ consumer, driven by commands as CloudEvents that [Windlet.Api](../Windlet.Api) has
already validated and gated, with the same JSON schema per command (`x-scope`, and `x-sender: person` where only the
signed-in person sends it) validated here again before anything is mapped. Every guard in an aggregate is a silent no-op:
the edge refuses in words first, and what cannot apply is not domain history.

```text
Windlet.Api (the edge: the schema, the two gates, the principal)  ──►  RabbitMQ  sbq-windlet-accounting
        │  a CloudEvent per command: dataschema <command>/1.0, source accounting, time = $applies
        ▼
┌────────────────────────────────────────────────────────────────────────┐
│ Host      the consumer: the queue, the store's client, host faults     │
│ Adapter   the schema catalogue (Schemas/<command>/1.0/schema.json),    │
│           a mapper per command, the Worker that loads, acts and saves  │
│ Domain    the aggregates, their commands and events, the services      │
│ Tests     NUnit over the Worker with an in-memory repository           │
└────────────────────────────────────────────────────────────────────────┘
        ▼  events on the account's stream (category WindletAccounting), read by the projections the API serves
KurrentDB
```

## The aggregates and their commands

| Aggregate (stream key) | Command | Who sends it | Records |
|---|---|---|---|
| `ManagingAccount` (the person's id, or the workspace's) | `onboard-individual` | the platform, on first sign-in | `IndividualOnboardedV1` |
| | `set-billing-identity` | the person or their agent; on a workspace, its owner | `BillingIdentitySetV1` |
| | `generate-api-key` | the person, signed in (a person's account only; 10 keys at most) | `ApiKeyGeneratedV2` |
| | `revoke-api-key` (`KeyId`) | the person, signed in, or the agent holding that key | `ApiKeyRevokedV2` |
| | `submit-feedback` (a person's account only; a repeated id, a closed account or more than 20 messages unanswered record nothing, and the edge refuses the last in words) | the person, signed in, or the account's agent | `FeedbackSubmittedV2`, with the path, the context and the trail, each entry that cannot be used dropped; `FeedbackSubmittedV1` is history |
| | `submit-support-reply` | an administrator, who is the command's sender | `SupportReplyPostedV3`; `SupportReplyPostedV1` and `V2` are history |
| | `send-support-reply-email` | the platform (the support email process manager) | `SupportReplyEmailedV1`, or `SupportReplyEmailRejectedV1` (the provider's status only, or "no address") when it cannot go for good; a failure that decided nothing records nothing and pauses the provider for a minute. As for an invitation's, without `MAILGUN_API_KEY` nothing is sent or recorded |
| | `send-idle-node-email` | the platform (the market's process manager, for each idle stretch the market told and again until one of these events records it, Windlet.Ui#204) | `IdleNodeEmailedV1` for each person emailed (`Node`, `Since`, `MemberId`, never an address, and `StillOwed`, how many more people wait with nothing recorded: market-pm asks again until it reads 0), or `IdleNodeEmailRejectedV1` (the provider's status only) when it cannot go for good: a workspace's owner and admins, on its `Collaborating` stream, or the person of a person's own account, on its `ManagingAccount` stream; nothing for one already emailed or refused for that stretch, with no address, on an account closed, or when the provider decided nothing |
| | `close-account` | the person, signed in (a person's account only) | `AccountClosedV1` |
| | `set-setting` (one of the account's own settings, each its own timeline; the API's catalogue says which and what values) | the person, signed in, or the account's agent | `TenantSettingSetV1`, only when the value changes |
| | `set-model-provider-key`, `clear-model-provider-key` (the person's own key for the Console, encrypted with `ENCRYPTION_KEY`; only its last four characters beside it) | the person, signed in, or the account's agent | `ModelProviderKeySetV1`, `ModelProviderKeyClearedV1`; without `ENCRYPTION_KEY` nothing is recorded (logged) |
| | `record-object-stored`, `record-object-deleted` (names the upload it deletes; still taken after close, which deletes the prefix) | the platform, once the API has completed an upload or deleted an object in the account's prefix (Windlet.Ui#49) | `ObjectStoredV1` (once per upload, with the bytes a replaced key held), `ObjectDeletedV1` (with the bytes held) |
| | `set-object-keep` (one object's own value of how long it is kept, for the upload the key holds: Days from its store, 0 until deleted, or Until a moment; neither gives it back to the account's; `record-object-stored`'s `KeepDays` records it at the store, Windlet.Ui#248) | the platform, for the account's `set-expiry` or upload | `ObjectKeepSetV1`, only when the value changes |
| | `add-model-tag`, `remove-model-tag`, `set-model-name` (what the account says of one of its models, a folder of its storage by its prefix, for the anchor it was stored by, its order or, with `AnchorKey`, the upload of the file that makes it a model (its first model file, its `results.md` only when it holds none): a folder stored again is another model, which starts with no tags and no name; a tag is `[a-z0-9._-]`, 1 to 32, at most 16 held, `hidden` aside so any model can be hidden; a name at most 80 characters, null giving back the name made for it, Windlet.Ui#276) | the platform, for the account's `tag-model`, `untag-model` and `name-model` | `ModelTagAddedV1`, `ModelTagRemovedV1`, `ModelNameSetV1`, only when what the model holds changes, never for a command stamped at or before that tag's or name's last change, nor for an upload's anchor its `AnchorKey` no longer holds, nor over another anchor whose file still holds it and was stored at or after this one's, so a late command for a model stored before never wipes what the one stored since holds |
| | `record-output-failure` | the platform, when the market recorded `OutputFailed` | `OutputFailureRecordedV1`, once per order: the reason, for the credit the bill will give |
| `Collaborating` (the workspace's id, beside its `ManagingAccount`) | `create-workspace` | the person or their agent, on their own route (a name alone; the edge mints the id) | `WorkspaceCreatedV1` here, then `WorkspaceOnboardedV1` on the account |
| | `invite-member`, `cancel-invitation` | any member, on the workspace's route | `MemberInvitedV1` (with `Role`, always `member`: the owner's `set-member-role` makes one an admin afterwards; waits 14 days), `InvitationCancelledV1` |
| | `send-invitation-email` | the platform (the invitation process manager) | `InvitationEmailedV1`, or `InvitationEmailRejectedV1` (the provider's status only) when the address is refused for good; a failure that decided nothing records nothing and pauses the provider for a minute. Mailgun, only with `MAILGUN_API_KEY`: without it nothing is sent or recorded, and the next alignment tries again |
| | `accept-invitation`, `decline-invitation` | the account holding the invited email, on its own route | `MemberJoinedV1` (with `Role`), `InvitationDeclinedV1` |
| | `remove-member`, `hand-over-workspace`, `set-member-role` | the owner, on the workspace's route | `MemberRemovedV1`, `WorkspaceHandedOverV1`, `MemberRoleSetV1` |
| | `connect-directory`, `admit-member` (Windlet.Ui#41: every field is what the edge read in the provider's signed token; the directory is the Entra tenant id or the Google Workspace domain, a person the provider's id of them, never an email) | the platform, when the workspace's owner signs in to their company's directory to connect it, and when someone of it signs in | `DirectoryConnectedV1` and the owner's `MemberIdentityLinkedV1`; `MemberAdmittedV1`, or `MemberJoinedV1` when an invitation to their email is waiting, which it takes up (someone the owner removed only so, by one made since to the email they had there), and `MemberIdentityLinkedV1`. Whether the directory alone lets someone in (`directory.admits`) is the edge's setting |
| | `disconnect-directory` | the owner, on the workspace's route, or an administrator | `DirectoryDisconnectedV1`; the identities are kept, so the same directory connected again finds its people |
| | `leave-workspace` | a member, on the workspace's route; the owner only alone | `MemberLeftV1`, or `WorkspaceClosedV1` and `AccountClosedV1` for the last one out |
| | `close-workspace` | the owner, on the workspace's route | `WorkspaceClosedV1`, `AccountClosedV1` on the account |
| `Registering` (the registration id, the agent's device code) | `request-registration`, `claim-registration` | the platform's device and token endpoints | `RegistrationRequestedV1`, `RegistrationClaimedV1` (and `ApiKeyGeneratedV2` on the account) |
| | `approve-registration`, `deny-registration` | the person, signed in | `RegistrationApprovedV1`, `RegistrationDeniedV1` |
| `AdminRegistering` (the registration id) | `request-admin-registration`, `claim-admin-registration` | the platform's admin endpoints | `AdminRegistrationRequestedV1`, `AdminRegistrationClaimedV1` |
| | `approve-admin-registration`, `deny-admin-registration` | an administrator, signed in | `AdminRegistrationApprovedV1`, `AdminRegistrationDeniedV1` |
| `Administering` (the administrator's id) | `revoke-admin-key` | the administrator, or the platform | `AdminKeyIssuedV1` (from a claim), `AdminKeyRevokedV1` |
| `ConfiguringPlatform` (the platform's id, `platform-001`) | `set-platform-setting` | an administrator, or their agent | `PlatformSettingSetV1` |
| `Funding` (the id of the tenant that spends the cash, a person's or a workspace's) | `grant-cash` | an administrator, or their agent | `CashGrantedV1`, once per `GrantId`, in whole millionths of the menu's currency |
| | `record-cash-bought` | the platform (the edge's webhook) | `CashBoughtV1`, once per `PaymentRef`, the amount before tax |
| | `draw-cash` | the platform (funding-pm, from an order's `RunMeteredV1`) | `CashDrawnV1`, once per `Ref`, the order's metered amount |
| | `record-cash-taken-back` | the platform (the edge's webhook) | `CashTakenBackV1`, once per `Ref`, a refund or a dispute's withdrawal; it can leave the balance below zero |
| | `record-cash-restored` | the platform (the edge's webhook) | `CashRestoredV1`, once for a `Ref` taken back, for no more than was taken |
| | `refund-cash` | an administrator, or their agent | nothing: it asks the payment provider through the seam (`IPaymentProvider`), and the provider's webhook brings the fact. Only with `PAYMENTS_API_KEY`; without it, or for a payment it does not hold, more than is left, less than a whole cent or a refund id already on the payment, nothing is asked |

Each command's schema is under `src/Adapter/Schemas/<command>/1.0/schema.json`, in the shape of the API's catalogue; its
`x-scope` (`platform`, `tenant`, `admin`) and `x-sender` are the edge's gates, and the Worker refuses a payload the schema
does not allow before any mapper sees it. A command's `time` is its `$applies`: the account keeps the instant of its last
change, and a command stamped at or before it is a redelivery or an out-of-order replay and changes nothing. The one
exception is an agent's claim through an approved registration: it records its key whenever it comes, once per key, unless the account already holds 10, when it records nothing and the registration stays approved (a
hash the account has held is never recorded again), and never moves that instant back.

**An account's cash** (Windlet.Ui#96) is its own stream on the tenant's id, beside `ManagingAccount` under the same id: that stream
takes nothing after close, and money can still move after it. Every change of money is one fact, taken once by what it is for, so a redelivery adds
nothing; the balance is what the facts add up to, which the Synchroniser folds. Whether the account is open is the edge's to refuse in words.
Bought cash is the provider's word alone: the edge verifies its webhook and sends the platform commands, with the provider's own references as the ids, so a
replayed notification appends nothing. A fact taken back is taken in whatever order it arrives, since the money has gone either way; no card, brand, digits
or tax id ever lands on the stream.

**The platform's settings** (Windlet.Ui#47) are one stream, each setting its own timeline: a name (`registry.quota_bytes`),
its value as text and when; who set it is the command's sender, in the metadata. What a name means, its type, bounds and default are the edge's
catalogue, which refuses in words; here a value the setting already holds, or a command stamped at or before that
setting's last change, appends nothing.

**The billing identity** (legal name, registration or VAT number, address lines, country, postal code, state, billing email) is what an
invoice names: either kind of account may set one and changes it whole; a workspace is created without one.
**Keys**: an account holds up to 10 named agent keys by id, each minted on the account page or claimed by an approved agent,
each revoked on its own, and a new one replaces nothing; the one key an `ApiKeyGeneratedV1` left is `default`. A workspace takes
none (its shared key is Windlet.Ui#93 slice 6). **Closing** is for good, for either kind: the keys go
with it, nothing lands on the stream after it. A workspace closes only with `close-workspace` or its last person leaving,
never `close-account`.

**A workspace's two aggregates** share its id, on two streams. Its create saves the people first and its close saves the
account first, so a crash between the two saves is healed by the redelivery. A workspace's commands stamp its id as
`tenant-id`, whatever route they came in on: its partition is where the Synchroniser folds its people. Who acted is written
by the edge from the credential, and a person's id is trimmed and lowercased as the read model keys it. The bounds are 50
people and 50 waiting invitations; the edge refuses them in words, along with a person's 10 owned workspaces, which only it
can count.

## Run it

```bash
cd src
dotnet build Windlet.Accounting.slnx
dotnet test Windlet.Accounting.slnx
```

The tests need nothing: they drive the Worker with an in-memory repository that rebuilds every aggregate from its stream.
The host needs a KurrentDB and a RabbitMQ; `appsettings.Development.json` points at local ones (`EVENTSTORE_LINK`,
`BUS_LINK`), and production gets every value from the environment under the same names (`QUEUE_NAME`, `EVENT_CATEGORY`,
`REGISTRATION_TTL_MINUTES`, the store's certificate when it has one, and for an invitation's or a support answer's email `MAILGUN_BASE_URL`,
`MAILGUN_DOMAIN`, `MAILGUN_FROM` (an answer goes from `support@windlet.io` whatever it says), `PUBLIC_APP_URL` and the secret `MAILGUN_API_KEY`: without the key nothing is sent and nothing is
recorded; for a refund the secret `PAYMENTS_API_KEY`, a restricted key that writes and lists refunds and reads Checkout Sessions, which a development host takes in
test mode alone; for a person's own model key the secret `ENCRYPTION_KEY`, the same as Windlet.Api's `Console:EncryptionKey`: without it a key set is logged and
not recorded). No secret is ever committed.

```bash
dotnet run --project Host          # consumes sbq-windlet-accounting
```

The local gate, the one CI runs: build and test in Release, ending in `GATE GREEN`:

```bash
pwsh scripts/gate.ps1        # or scripts/gate.sh
```

## How it is built and shipped

The workspace's lifecycle is [`Windlet.Api/SDLC.md`](https://git.dotquant.io/amarcode-studios/Windlet.Api/src/branch/main/SDLC.md), with the local testbed `Windlet.Api/TESTBED.md`: every change on
`main`, proven on the testbed and reviewed (`/windlet-review`) before the push, then deployed by
`Windlet.Api/testbed/deploy-prod.sh`. This repository's own rules are [`.github/instructions/general.instructions.md`](.github/instructions/general.instructions.md);
[`CLAUDE.md`](CLAUDE.md) is the assistant's reading of both.
