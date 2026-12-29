# Changelog

All notable changes to **Tamp.MicrosoftStoreCli** are recorded here.

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/);
versions follow [SemVer](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [0.4.0] - 2026-12-28 - `MsStore.Publish` can publish a built MSIX

Every verb the package emits was run against msstore 0.3.9 and 0.4.5. Two were refused, and one was accepted with the wrong meaning.

### Fixed

- **`MsStore.Publish` with `SetInputFile` never published anything** ([#17](https://github.com/tamp-build/tamp-msstore-cli/issues/17)). It emitted `--inputFile`, which `msstore publish` does not have, so msstore answered `Unrecognized command or argument '--inputFile'` and exited with 1. This was the README's own example. msstore takes a built package as the positional argument, and that is what is emitted now: `msstore publish app.msix --appId ...`.
- **`MsStore.Flights.Submission.Update` with `SetSkipInitialPolling` was refused** in the same way: the flight verb has no `--skipInitialPolling`. It never polls before it updates, so the setting is now ignored. `MsStore.Submission.Update` and `UpdateMetadata` do have the option and are unchanged.
- **`MsStore.Flights.Create` with more than one group ID sent them as a single ID**, joined with commas. Each ID now gets its own `--group-ids`. One group ID was always correct.

### Added

- `SetPackageFile` / `PackageFile` on `MsStorePublishSettings`: the built `.msix`, `.msixbundle` or `.msixupload` to publish. It takes the place of `PathOrUrl`.
- `SetInputDirectory` / `InputDirectory` on `MsStorePublishSettings`: `--inputDirectory`, the directory that holds the packages of the project at `PathOrUrl`.

### Deprecated

- `InputFile` / `SetInputFile` on `MsStorePublishSettings`. They now do what `PackageFile` does, and a `PathOrUrl` set next to them is not used.
- `SkipInitialPolling` / `SetSkipInitialPolling` on `MsStoreFlightSubmissionUpdateSettings`. They have no effect.

### After upgrading

- Replace `.SetPathOrUrl(...).SetInputFile(msix)` with `.SetPackageFile(msix)`. The old form works, with a compiler warning (CS0618) that fails a build that treats warnings as errors.
- **A publish target that always failed can now submit to the Store.** Add `SetNoCommit()` if you want a draft to look at first.
- msstore does not support an app's first submission from a loose package file. Make that one in Partner Center.

## [0.3.0] - 2026-11-20 - .NET 11 in, .NET 8 and .NET 9 out

### Changed

- **Multi-targets `net10.0;net11.0`** instead of `net8.0;net9.0;net10.0` ([ADR 0015](https://github.com/tamp-build/tamp/blob/main/docs/adr/0015-target-framework-strategy.md)). .NET 11 shipped 2026-11-10 and .NET 8 and .NET 9 reached end of support the same day; the rule is to add a TFM the day a release ships and drop one the day Microsoft ends its support. `global.json` pins SDK 11.0.100.

  **If you target `net8.0` or `net9.0`, stay on the previous version** — this one carries no assets your project can resolve.

- **`Tamp.*` pinned to 1.21.0**, which carries a SARIF fix worth knowing about if this project's output is read as evidence: before 1.21.0, a SARIF result whose scanner omitted `level` was read as `none` — the least severe value — instead of the declared `warning`, on every runtime before net11 ([tamp#166](https://github.com/tamp-build/tamp/issues/166)).

- **Publishing moved to nuget.org trusted publishing (OIDC).** The `tamp_nuget_api_key` org secret expired 2026-11-01 along with every other pre-2026-08-17 nuget.org key. The publish job now mints a short-lived key from its own OIDC token, so there is no long-lived credential to rotate or leak.

## [0.2.1] — 2026-09-27

### Added

- Package now ships XML documentation files (`.xml`) alongside the assembly, so consumers get IntelliSense and API docs. (Mirrors [tamp-build/tamp#3](https://github.com/tamp-build/tamp/pull/50).)


## [0.2.0] — `MsStore.EnsureInstalled` Windows auto-install (TAM-199)

### Added

- **`MsStore.EnsureInstalled(version?, installDir?, httpClient?)`** —
  idempotent Windows installer for the msstore-cli binary. Downloads +
  extracts the GitHub release zip when the binary isn't already present
  at the requested version. Returns the resolved `AbsolutePath` to
  `msstore.exe` for piping into `new Tool(...)` and onward to
  `MsStore.Publish` / `MsStore.Reconfigure`.

  ```csharp
  // Wire it into the build script's tool-resolution step.
  readonly Tool MsStoreCli = new Tool(MsStore.EnsureInstalled());

  Target Publish => _ => _
      .Executes(() => MsStore.Publish(MsStoreCli, s => s
          .SetPackageFile(MsixOut)
          .SetAppId(ProductId)));
  ```

  Default version: **0.3.9** (the upstream version this satellite is tested
  against — matches the README pin). Default install dir:
  `%LOCALAPPDATA%\Programs\msstore-cli`. Both overridable.

### Why

DasBook canary friction batch #1 follow-up (2026-05-13). msstore-cli is
NOT on winget; the upstream `microsoft/msstore-cli` publishes only
release archives. Every Windows adopter was writing the same 4-line
PowerShell snippet to install + add-to-PATH. Lifting that into a typed
build-graph step makes version drift visible to CI and removes the
hand-rolled bootstrap.

### Platform support

- **Windows** — full auto-install via GitHub release zip.
- **macOS / Linux** — `PlatformNotSupportedException`. The recommended
  install path on those platforms is
  `brew install microsoft/msstore-cli/msstore-cli`, which Tamp does NOT
  displace (per the build-chain-vs-build-tool creed — brew owns this use
  case). On non-Windows, resolve via `[FromPath("msstore")]` after
  brew-installing.

### Idempotency

A marker file `<installDir>/.tamp-msstore-version` records the installed
version. Second call with the same version is a no-op (no network I/O,
no extract). Changing the version forces a re-install (full wipe of the
install dir then fresh extract — prevents stale executables shadowing
the new version on PATH).

### Tests

19 new tests in `MsStoreInstallerTests` — happy path, URL shape, idempotency,
version-change re-install, marker-missing re-download, HTTP-error wrapping
with diagnostic message, missing-binary-in-zip detection, null/empty arg
validation, default install dir under `LocalApplicationData`, stale-file
cleanup. Uses an injected fake `HttpClient` handler — no network I/O in
test runs.

## [0.1.0] - 2026-05-13

### Added

- Initial release. Wraps the Microsoft Store Developer CLI
  ([microsoft/msstore-cli](https://github.com/microsoft/msstore-cli), v0.3.9
  baseline). Filed under TAM-192. Final stage of the DasBook-style Rust →
  Tauri → MSIX → Microsoft Store ship chain, slotting downstream of
  `Tamp.Msix`.

#### Authentication

- **`MsStore.Reconfigure(...)`** — `msstore reconfigure`. Three auth selectors,
  mutually exclusive:
  - `SetClientSecret(Secret)` — typical CI shape, service principal +
    client secret. `Secret`-typed so the value is masked in `CommandPlan` trace.
  - `SetCertificateThumbprint(string)` — cert from machine certificate store.
  - `SetCertificateFilePath(string)` + optional `SetCertificatePassword(Secret)` —
    PFX file path; password is `Secret`-typed.

  Auth-selector mutual exclusion is enforced at `ToCommandPlan(...)` time.

- **Requires Tamp.Core ≥ 1.5.1.** The 1.5.1 patch grants
  `InternalsVisibleTo` for `Tamp.MicrosoftStoreCli` so the wrapper can
  `Reveal()` cert/secret values into the `--clientSecret` /
  `--certificatePassword` arguments. Tamp.Core 1.5.0 will not work — the
  package depends on `[1.5.1,)`.

#### Primary verb

- **`MsStore.Publish(...)`** — `msstore publish`. The load-bearing verb:
  - `SetPathOrUrl(string)` — project root or PWA URL (required).
  - `SetInputFile(string)` — path to existing `.msix` / `.msixupload`; this is
    the "upgrade an MSIX as a new submission" path.
  - `SetAppId(string)` — Partner Center product ID override.
  - `SetNoCommit(bool)` — leave the submission in draft state.
  - `SetFlightId(string)` — ring/insider rollout.
  - `SetPackageRolloutPercentage(int)` — gradual rollout %, validated 0-100
    at `ToCommandPlan` time.

#### Submission lifecycle (fine-grain)

- **`MsStore.Submission.{Status, Get, GetListingAssets, UpdateMetadata, Update, Poll, Publish, Delete}`** —
  the canonical "get → mutate JSON → update → publish → poll" flow. `Delete`
  defaults `--no-confirm` ON for CI safety.

#### Flights (ring deploys)

- **`MsStore.Flights.{List, Get, Create, Delete}`** — flight management.
  `Create` validates that at least one group ID is supplied (Partner Center
  requires it).
- **`MsStore.Flights.Submission.{Get, Delete, Update, Publish, Poll, Status}`** —
  flight-specific submission lifecycle.
- **`MsStore.Flights.Submission.Rollout.{Get, Update, Halt, Finalize}`** —
  gradual flight rollout knobs. `Update` validates percentage 0-100.

#### Apps directory + project verbs

- **`MsStore.Apps.{List, Get}`** — Partner Center app catalog queries.
- **`MsStore.Init(...)`** / **`MsStore.Package(...)`** — project scaffolding /
  packaging for shapes msstore-cli understands natively (WinUI, .NET MAUI,
  Flutter, Electron, React Native for Desktop, PWA, UWP). DasBook-style
  Tauri ship chains do their own packaging via `Tamp.Msix`; these verbs are
  here for adopters whose project shape is auto-discoverable.

#### Info / settings / raw

- **`MsStore.Info(...)`** — diagnostic snapshot.
- **`MsStore.SetPdn(...)`** — global Publisher Display Name.
- **`MsStore.Raw(...)`** — escape hatch.

### Validation surface

- Auth selector mutual exclusion (`ClientSecret` ⊕ `CertificateThumbprint` ⊕ `CertificateFilePath`).
- `CertificatePassword` requires `CertificateFilePath` to also be set.
- `PackageRolloutPercentage` 0-100 on both `Publish` and
  `Flights.Submission.Rollout.Update`.
- Required positional arguments (`ProductId`, `FlightId`, `PathOrUrl`,
  `PublisherDisplayName`, etc.) checked at `ToCommandPlan` time with
  helpful messages that name the missing setter.

### Tests

- 43 unit tests covering positive verb-shape paths plus negative cases
  (mutual exclusion, range validation, missing-required-arg, all surfaces
  except true CLI execution).

### Notes

- **msstore-cli is officially "(preview)"** at the time of this writing.
  Adopters should pin a specific CLI version in CI (download a tagged
  release archive; the Homebrew tap has no versioned formulae) rather than tracking latest. The wrapper
  is built against and tested against the v0.3.9 verb surface (January 2026).

- Fourth non-.NET satellite, following `Tamp.Cargo`, `Tamp.Tauri.V2`,
  `Tamp.Msix`. Closes the DasBook ship chain: every stage from `cargo build`
  to "submission live in Microsoft Store" is a typed step in the build graph
  — no Partner Center web UI required.
