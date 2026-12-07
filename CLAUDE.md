# CLAUDE.md

How Windlet is built and shipped is [`Windlet.Api/SDLC.md`](https://git.dotquant.io/amarcode-studios/Windlet.Api/src/branch/main/SDLC.md), the one lifecycle of the five
Windlet repositories, with the local testbed `Windlet.Api/TESTBED.md`; this repository's own rules are
[`.github/instructions/general.instructions.md`](.github/instructions/general.instructions.md). Read both before changing anything, and keep them the current rule when a change moves the process. What the component is and how to
run it is [`README.md`](README.md). In short:

- Every change is made on `main`, one commit per piece of work, the subject one plain sentence saying what changed and
  why, with no type prefix; the one prefix is `Review:` on a commit that answers the review. Commits end with `Co-Authored-By: Claude Fable 5.1 <noreply@anthropic.com>`. No branch,
  no pull request. Open work is an issue in Windlet.Ui on git.dotquant.io (worked with
  `python C:/code/deploy-local/forgejo_issue.py --repo Windlet.Ui`, Windlet.Api/SDLC.md section 1), never a plan
  file or a `TODO`.
- Three gates before every push, in this order: the local gate, `scripts/gate.ps1` (or `scripts/gate.sh`), builds and
  tests in Release and must end in `GATE GREEN`; the testbed's lanes for this repository (`Windlet.Api/TESTBED.md`), after
  `Windlet.Api/testbed/restart-component.ps1 accounting`; then the review, `/windlet-review`, every finding fixed on `main`
  with a test or set aside with its reason. The gates run again on the head that is pushed; after the push,
  `Windlet.Api/testbed/deploy-prod.sh accounting` deploys it to windlet.io.
- An identity is a person or a workspace; the word in the model is workspace. A command is a schema under
  `src/Adapter/Schemas/<command>/1.0/` with `x-scope` (and `x-sender: person` when only the signed-in person sends it),
  a command class under `src/Domain/Commands`, a mapper under `src/Adapter/Mappers`, a handler in the Worker, a payload
  sample under `src/Tests/PayloadSamples` and a test that drives it through the Worker and reads the events. Every guard
  in an aggregate is a silent no-op; the edge refuses in words first. An event's constructor mirrors its properties name
  for name; an event on a stream is never changed, only versioned.
- No secret in any file: the store and the broker come from the environment or from the placeholders in
  `appsettings.Development.json`; a key is a hash on the stream, never the key; a registration id never reaches a log.
  No release and no version bump unasked.
- Windlet bills by usage, from the market's events: no plan, licence or subscription comes back onto an account. A
  workspace's people are on `Collaborating`, beside its `ManagingAccount` under the same id; it takes no key yet. Its roles are owner, admin and member, the admin role set by
  `set-member-role` (Windlet.Ui#172); custom roles and its shared key follow Windlet.Ui#93's slices, never a guess.
