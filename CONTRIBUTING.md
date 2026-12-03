# Contributing — Gengfu

How to set this repository up, and what its releases need. The rules for working in it are
[AGENTS.md](AGENTS.md), and its tasks and releases run by the lifecycle kit.

## Local setup

1. Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
   and clone the repo. Windows 11 is needed to build and run the app.
2. Wire the git hooks: `powershell -File scripts/setup.ps1`. The commit hook checks the
   staged files' size and format and scans them for secrets. The scan needs
   [gitleaks](https://github.com/gitleaks/gitleaks) 8.19 or later, which has the `git`
   command the hook runs: `winget install --id Gitleaks.Gitleaks --exact --scope user`,
   then restart the shells and apps you commit from. Where it is missing, the commit hook
   says its scan did not run.
3. There is no `.env`. The app keeps its settings in `%AppData%\Gengfu`, or in
   the folder the `GENGFU_HOME` environment variable names.

## Releasing

The lifecycle kit's release skill
([skills/release/SKILL.md](https://github.com/orwir/lifecycle-kit/blob/main/skills/release/SKILL.md))
runs a release, its stops and a hotfix included, and reads these specifics. How a release is
built, published and rolled back: [release.md](docs/guides/release.md).

- **The version** lives in `Directory.Build.props` (`<Version>`).
- **A test build,** `X.Y.Z-rc.N`, leaves `CHANGELOG.md`'s `[Unreleased]` undated: its
  entries are the build's notes ([release.md § Versions](docs/guides/release.md#versions)).
  Its release commit bumps only the version (the skill's step 4), and the review and the
  corrections (steps 6 and 7) read the entries left under `[Unreleased]` as intended.
- **Ship:** `release.yml`, dispatched on the reviewed commit; it builds, test-installs,
  and publishes the release and its tag last
  ([release.md § The release run](docs/guides/release.md#the-release-run)).
- **Verify:** the release lists the files
  [release.md § What a release is](docs/guides/release.md#what-a-release-is) names,
  with the version's notes; the published Setup, run on a Windows 11 PC without a
  developer's tools (Windows Sandbox will do), or an installed Gengfu updating
  itself, shows the new version in Settings › General.
