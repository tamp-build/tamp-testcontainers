# Changelog

All notable changes to this package are recorded here. [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) format; [SemVer](https://semver.org/spec/v2.0.0.html) versions.

## [Unreleased]

## [0.2.3] - 2026-12-28 - a Docker daemon that is down is no longer reported as available

### Fixed

- **`Testcontainers.Probe` and `RequireOrSkip` took exit code 0 of `docker info` as "Docker is available"** (#22). Docker CLI 23.0 through 28.0.4 exits 0 when it cannot reach the daemon: it prints the error on stderr and an empty version on stdout. With one of those CLIs and the daemon stopped, or its socket not readable by the build user, `Probe()` returned `IsAvailable = true`, an `.OnlyWhen(...)` gate let the target run, and `RequireOrSkip()` did not throw. Debian 13 (26.1.5) and Ubuntu 26.04 (27.5.1) package such a CLI. CLI 28.1 and later exits 1 when it cannot connect, but still exits 0 with an empty version when the daemon answers with an error, so there the same wrong answer was possible too.

  Docker now counts as available only when `docker info` exits 0 **and** prints a server version. Otherwise `UnavailableReason` carries the first line of the CLI's error.

- **The output of `docker info` is waited for.** It was read only if it had already arrived at the moment the process ended, so a healthy daemon could be reported with an empty `DockerInfoOutput`.

**After upgrading** there is nothing to change. A target that used to start and then hang or fail on such a machine is now skipped by its `OnlyWhen` gate, or stopped by `RequireOrSkip` with the reason. If a build that "passed" now skips its integration tests, read the reason: the daemon was not reachable before either.

## [0.2.2] - 2026-12-25 - built against Tamp 1.21.2

### Changed

- Built against Tamp 1.21.2 (was 1.21.1). No change to the API or to what the package does.


## [0.2.1] - 2026-12-08 - docker launched by its absolute path

### Security

- **`Testcontainers.Probe` runs `docker info` by its absolute path.** It started a bare `docker`, which the OS looks up again at launch; it now resolves `docker` with Tamp's own PATH walk (`Tool.TryFromPath`) and starts that file (Sonar S4036). A missing CLI is reported exactly as before: "`docker` CLI not found on PATH".

### Changed

- Built against Tamp 1.21.1 (was 1.21.0) and Microsoft.SourceLink.GitHub 11.0.101.

## [0.2.0] - 2026-11-20 - .NET 11 in, .NET 8 and .NET 9 out

### Changed

- **Multi-targets `net10.0;net11.0`** instead of `net8.0;net9.0;net10.0` ([ADR 0015](https://github.com/tamp-build/tamp/blob/main/docs/adr/0015-target-framework-strategy.md)). .NET 11 shipped 2026-11-10 and .NET 8 and .NET 9 reached end of support the same day; the rule is to add a TFM the day a release ships and drop one the day Microsoft ends its support. `global.json` pins SDK 11.0.100.

  **If you target `net8.0` or `net9.0`, stay on the previous version** — this one carries no assets your project can resolve.

- **`Tamp.*` pinned to 1.21.0**, which carries a SARIF fix worth knowing about if this project's output is read as evidence: before 1.21.0, a SARIF result whose scanner omitted `level` was read as `none` — the least severe value — instead of the declared `warning`, on every runtime before net11 ([tamp#166](https://github.com/tamp-build/tamp/issues/166)).

- **Publishing moved to nuget.org trusted publishing (OIDC).** The `tamp_nuget_api_key` org secret expired 2026-11-01 along with every other pre-2026-08-17 nuget.org key. The publish job now mints a short-lived key from its own OIDC token, so there is no long-lived credential to rotate or leak.

## [0.1.1] — 2026-09-27

### Added

- Package now ships XML documentation files (`.xml`) alongside the assembly, so consumers get IntelliSense and API docs. (Mirrors [tamp-build/tamp#3](https://github.com/tamp-build/tamp/pull/50).)
