# How Windlet.Accounting is built and shipped

> Written 2026-10-23, when the component started from a copy of DotQuant's accounting component (behavioralstate/spec#123,
> slice 1) and took Windlet.Api's lifecycle with it: every change on `main`, reviewed and proven locally before the push,
> and the push is the release. This is the one place the lifecycle is written down. Open work of any kind (a task, a bug,
> an owner decision, the plan of a feature) is an issue on the Behavioralstate board (behavioralstate/spec, the
> `windlet-01` epic #55 and its slices), never a file.

## 1. Intake — a request becomes a plan before it becomes code

- Requests arrive from the owner and from the API's builder (what the edge needs recorded or served, as a comment on the
  slice's issue). Ambiguity is resolved by reading the live system and the spec, never by guessing.
- Anything spanning more than one repository gets an issue on the board: the problem; the outcome from the agent's
  side; numbered decisions; changes by repository; the order in slices; what waits on the owner. The issue IS the plan:
  no plan, task list or TODO document is kept as a file, in any repository, because a file of open work goes stale the
  day after it is written and then reads as true. When the feature is live the issue closes, and the principles it
  established move into this file or the README.
- **Status**: Backlog when it cannot start yet; Ready when it can be picked up; In progress once work starts; In
  review from the review pass until the push (§4); Done when it closes.

## 2. Design rules every change is held to

- A command exists only when it has a schema (`src/Adapter/Schemas/<command>/1.0/schema.json`, with `x-source`,
  `x-scope`, and `x-sender: person` where only the signed-in person sends it), a mapper, a handler in the Worker, a
  payload sample and a test. The schema is the API's catalogue entry too: the edge validates and gates on it before the
  command is queued, and the Worker validates against the same catalogue before it maps. The word is organisation,
  never workspace.
- Every guard in an aggregate is a silent no-op: the edge refuses in words first, and what reaches the stream that
  cannot apply (a redelivery, an out-of-order replay, an unusable value) is not domain history. A command's `time` is
  its `$applies`, the only clock a change is judged against, with the platform's clock as the fallback the host hands in.
- Facts are events on the account's stream, keyed by the person's sign-in subject or the organisation's
  platform-minted id (two aggregates may share an organisation's stream id, as Sudio's do); an event's constructor
  mirrors its properties name for name, because the store rebuilds it through the constructor, and an event that exists
  on a stream is never changed, only versioned.
- Credentials are hashed at rest and never on a stream in clear; a registration id is a device code and never reaches
  a log line. No secret in any file of the repository: the host reads the environment, and
  `appsettings.Development.json` holds only local placeholders.
- A message is dead-lettered only when the message is at fault (a schema refusal, an unknown command); a host that cannot
  run its own code stops and leaves the message queued (`HostFault`).

## 3. Build — tests first, in a fixed order

- Domain (the event, the command, the aggregate) → Adapter (the schema, the mapper, the Worker's handler) → Tests (the
  behaviour through the Worker with the in-memory repository, assertions on the events) → README.
- A behavioural change is proven through the Worker: every test drives a CloudEvent sample through the catalogue, the
  mapper and the aggregate, and reads the events the repository stored. The host is run against a local KurrentDB and
  RabbitMQ when a change touches the consumer or the store's client.
- A failing count is never reported as passing.

## 4. Ship — review, prove, push to `main`

- **Every change is made on `main`.** No feature branches, no pull requests: one commit per piece of work, the subject
  one plain sentence saying what changed and why, no type prefix. A commit that finishes an issue says so in its body
  and ends with the Claude Code attribution line. `main` stays protected against deletion and force-pushes.
- **Before the push, two gates, in this order; nothing is pushed while either is open.**
  1. **The local gate**: `scripts/gate.ps1` (or `scripts/gate.sh`) builds and tests the solution in Release and must end
     in `GATE GREEN`. CI runs the same script on the push. A component has no manifest, so there is no `best-validate`
     here: that is the API's gate.
  2. **The review**: `/workspace-review` with this repository as its argument, a reviewer that has not seen the
     conversation reading everything `main` holds that `origin/main` does not. The author's session verifies each
     finding and fixes it on `main` with a test, or sets it aside with its reason; nothing is dropped silently. Work
     changed after the review is reviewed again, for what is new. The local gate then runs on the head that is pushed.
- **The push is the release**: `git push origin main`, a fast-forward. The first push of this repository is on the
  owner's word.
- CI (`.github/workflows/ci.yaml`) runs the gate on every push to `main`, then builds the image
  `ghcr.io/amarcode-studios/windlet-accounting:<sha>`, pushes it to GHCR and opens the pull request on DotQuant.Iac
  that moves `upcloud/windlet/accounting/base/deployment.yaml` to it. The owner merges that pull request and Argo CD
  deploys it to the `windlet` namespace.

## 5. Verify, then close the loop

- After a push the API's builder runs the edge against this component's events and projections; what the API cannot
  read or record is a comment on the slice's issue, answered here.
- A slice's issue closes when every "done when" line on it holds and the gate of both repositories is green.

## 6. What we do not do

- No release versions: the sha is the version. No staging: the tests over the Worker are the testbed.
- No force-pushes, no skipped hooks, no push with an unfixed review finding or a red gate.
- No feature branches, no pull requests on this repository.
- No open work kept as a document, no `TODO` in the code: an issue on the board.
- No plan, licence or subscription on an account: Windlet bills by usage, from the market's events.
