# CLAUDE.md

How this repository is built and shipped is [`SDLC.md`](SDLC.md), the one place the lifecycle is written down; read it
before changing anything, and keep it the current rule when a change moves the process. What the component is and how to
run it is [`README.md`](README.md). In short:

- Every change is made on `main`, one commit per piece of work, the subject one plain sentence saying what changed and
  why, with no type prefix. Commits end with `Co-Authored-By: Claude Fable 5.1 <noreply@anthropic.com>`. No branch,
  no pull request. Open work is an issue on the Behavioralstate board (behavioralstate/spec, epic #55), never a plan
  file or a `TODO`.
- Two gates before every push, both mandatory and in this order: the local gate, `scripts/gate.ps1` (or
  `scripts/gate.sh`), builds and tests in Release and must end in `GATE GREEN`; then the review, `/workspace-review`
  with this repository as its argument, every finding fixed on `main` with a test or set aside with its reason. The
  local gate runs again on the head that is pushed. Nothing is pushed until both are done; the first push of this
  repository is on the owner's word.
- An identity is a person or an organisation; the word is organisation, never workspace. A command is a schema under
  `src/Adapter/Schemas/<command>/1.0/` with `x-scope` (and `x-sender: person` when only the signed-in person sends it),
  a command class under `src/Domain/Commands`, a mapper under `src/Adapter/Mappers`, a handler in the Worker, a payload
  sample under `src/Tests/PayloadSamples` and a test that drives it through the Worker and reads the events. Every guard
  in an aggregate is a silent no-op; the edge refuses in words first. An event's constructor mirrors its properties name
  for name; an event on a stream is never changed, only versioned.
- No secret in any file: the store and the broker come from the environment or from the placeholders in
  `appsettings.Development.json`; a key is a hash on the stream, never the key; a registration id never reaches a log.
  No release and no version bump unasked.
- Windlet bills by usage, from the market's events: no plan, licence or subscription comes back onto an account. An
  organisation takes no key and has no people here; what gives it either (the roles and the permission catalogue,
  `Collaborating` and the invitations, its own keys) follows spec#123's decisions, never a guess.
