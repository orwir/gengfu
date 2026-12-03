# Agent instructions — Gengfu

You are working in `orwir/gengfu`: a C# / .NET 10 Windows desktop app, a TeamSpeak bot that whispers jungle calls for Where Winds Meet guild wars on a clock matched to the in-game timer, in English and Russian. Setting up and the release specifics: [CONTRIBUTING.md](CONTRIBUTING.md).

This repository's tasks run by the lifecycle kit's `task.md`, in `method/` of the folder `lifecycle where` prints, with its clarify, review, complete and release skills; `.lifecycle.toml` holds this repository's settings for them. A link to the kit, in any file here, opens its `main` on GitHub: read the file at the same path in that folder instead, the release this machine runs.

**Hard gates:**
- Never commit, push, merge, release or close work without the maintainer's explicit go-ahead, except WIP commits on a feature branch, and never ship a release without that release's own "proceed".
- Never bypass a hook or a check (`--no-verify`, a skipped test, a suppressed warning): fix what it caught, or, if it is wrong, say so and propose a fix.
- Never commit or print a secret: the server password, the bot identity's private key, a token. Log the server address and the nickname instead; local test settings live in git-ignored `*.local.*` files.

## Commands

- Setup: `powershell -File scripts/setup.ps1`, once per clone: it wires the commit hook.
- The gate, as CI runs it: `scripts/check.sh` (build, format, every test project, `Gengfu.Core`'s line floor); given tests alone: `dotnet test Gengfu.slnx --filter "<tests>"`.
- Format: `dotnet format Gengfu.slnx --exclude lib`.
- Run: `GENGFU_HOME=<folder> dotnet run --project src/Gengfu.App`.

## Branching and commits

- Commit directly to `main`. A feature branch (`feat/…`, `fix/…`, `chore/…`) for work that lands as one over several commits or sessions, or is risky: a vendored-library update, a cross-cutting refactor.
- A push ships nothing: only a release publishes to players, by the kit's release skill and [CONTRIBUTING.md § Releasing](CONTRIBUTING.md#releasing), and its workflow creates the `v*` tag. Never create one by hand.
- Conventional Commits: `feat`, `fix`, `refactor`, `docs`, `test`, `chore` or `perf`, a scope by area where one fits (`fix(teamspeak): …`), an imperative subject under 72 characters, a body that says why.

## Task workflow

- **Parts a decision can touch:** the clock, speech, TeamSpeak, settings, the UI and the release, as the `area/…` labels name them.
- **Issues and pull requests:** a new issue takes the kit's `method/issue_template_task.md` or `issue_template_bug.md`, with one `type/…`, one `area/…` and one `priority/…` label; a pull request's body takes its `method/pr_template.md`.
- **The board:** moving a card from Backlog to Ready, and the order within Ready, are the maintainer's triage call; on that call `lifecycle board <N>... Ready [--after <M>]` places the cards in the order given, never one at a time to the top, which reverses it.
- **Steps this repository adds to a task:** a change to the main window, Settings or the app icon is drawn first in its design file ([design_language.md](docs/guides/design_language.md) § Screens), by the kit's `design_workflow.md`; a bug's root cause is confirmed from Gengfu's log (`gengfu.log` in its folder), Velopack's log for an install or an update ([release.md](docs/guides/release.md)), a live check on a real or local TeamSpeak server, a failing test, or the player's report.

### Definition of Done

1. **It serves the ticket's goal at real scale,** not only its named mechanism: a whole match, the longest locale (Russian), a real server. Where it serves the goal badly, raise it at Clarify.
2. **Used as a player uses it:** a UI change looked at running, in light and dark, English and Russian, by keyboard alone; a TeamSpeak change heard on a real server. Not having looked is a task not done. For a change a player sees, the hand-back's *For you* names what to try (the keyboard path, Russian, dark) and the command that starts the build from the tree holding the change (`GENGFU_HOME=<folder> dotnet run --project <tree>/src/Gengfu.App`), and the maintainer tries it there before the go-ahead.
3. **The docs are in sync,** by the table below, and a `CHANGELOG.md` entry for any change a player sees: one claim, at most 120 characters before the `(#N)`.

## Code and tests

- `src/Gengfu.App/`: the WPF shell, input, speech (Windows TTS to Opus), updates; thin, it wires Core to TeamSpeak. `src/Gengfu.TeamSpeak/`: the transport over TSLib. `src/Gengfu.Core/`: pure logic (clock, schedule, sync, settings model), **never referencing WPF, a Windows-only API or TSLib**.
- `tests/` mirrors `src/`: `src/Gengfu.Core/Foo.cs` is tested in `tests/Gengfu.Core.Tests/FooTests.cs`.
- Pure logic takes its time from a fake clock; integration tests hit a real filesystem and a real local socket, never a mocked one.
- `Gengfu.Core`'s 80% line floor, in `scripts/check.sh`, only moves up: a change below it adds tests.
- **Tests and checks run on folders of their own**, a temp folder for a `Session`, `GENGFU_HOME` for Gengfu, never on the player's settings, identity or install.
- `lib/` is vendored: change it only through the patch list in [lib/README.md](lib/README.md), never reformat it.
- The version lives only in `Directory.Build.props` (`<Version>`).
- Warnings are errors outside `lib/`. A comment says why, never what, in at most 6 lines a block, 12 a doc comment and 8 a file header (measured 2026-11-24 by the kit's `codebase_review.md` § Phase 2).
- Every UI edit reuses [design_language.md](docs/guides/design_language.md)'s tokens and components.

## Keep the docs in sync

Player docs come in pairs: a change to `README.md` or `docs/guide.md` changes its `.ru.md` twin in the same commit, in the app's own Russian labels (`src/Gengfu.App/Strings/Strings.ru.resx`). `docs/product/idea.md` is frozen.

| Change | Update |
| --- | --- |
| A control, screen or behaviour a player meets | both guides; both READMEs where their bullets or install steps change |
| A setting or a default | both guides and `docs/architecture/architecture.md` § Configuration |
| A component, a data flow or an integration | `docs/architecture/architecture.md` |
| A non-obvious decision | an ADR in `docs/adr/` and its row in `docs/README.md` |
| A UI component or pattern | `docs/guides/design_language.md` and the design canvas |
| A visible change to the main window or Settings | the teaser in both READMEs, which the maintainer re-renders from `orwir/gengfu-teaser` |
| A player journey added or removed | `docs/product/vision.md` § CUJs |
| A release or packaging change | `docs/guides/release.md`, and the install steps of both READMEs and guides where what a player does changes |

## Don't

- Add a dependency without a reason that pays for it.
- Merge a Dependabot PR unread: read the bump's changelog first; a patch or minor merges once CI is green, a major gets a manual review.
- Use emojis in code or docs unless asked.
- Run `git reset --hard`, force-push, delete a branch with unmerged work, or delete a player's settings or identity file without asking first.
