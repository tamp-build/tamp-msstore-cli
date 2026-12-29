# Tamp.MicrosoftStoreCli

> Wrapper for [`msstore-cli`](https://github.com/microsoft/msstore-cli) — Microsoft's official, cross-platform Microsoft Store Developer CLI. Automates Partner Center submissions so shipping an MSIX upgrade is a typed step in the Tamp build graph rather than a Partner Center web-UI ritual. Final stage of the DasBook-style Rust → Tauri → MSIX → Microsoft Store ship chain.

| Package | Status |
|---|---|
| `Tamp.MicrosoftStoreCli` | 0.4.0 |

## Why this exists

Every Microsoft Store developer who's done it knows: the Partner Center submission UI is genuinely painful. For an MSIX upgrade you click through "remove old package → save → add new package → set rollout → submit", once per release, by hand, in a browser. The CLI exists for exactly this case. It's just been a third-party-to-install tool you had to glue into your build.

`Tamp.MicrosoftStoreCli` makes the Microsoft Store submission a typed verb in the build graph:

- `MsStore.Reconfigure(...)` to set service-principal auth (Partner Center client-secret is a `Tamp.Core.Secret` so it's masked in command-line traces).
- `MsStore.Publish(...)` to submit a built MSIX as a new submission — supports rollout %, flight ring, draft mode (`NoCommit`).
- Fine-grain `MsStore.Submission.{Get, Update, Publish, Poll, Status, Delete}` for adopters who want explicit lifecycle control.
- Full `MsStore.Flights.*` surface for ring/insider deploys.

Together with `Tamp.Cargo` + `Tamp.Tauri.V2` + `Tamp.Msix`, the entire "Rust app → Microsoft Store published submission" path becomes one `dotnet run -- Publish --version 1.0.6`. No bash. No web UI. No tribal-knowledge memo.

## Install

```bash
dotnet add package Tamp.MicrosoftStoreCli
```

Multi-targets net10.0 / net11.0. Built against `Tamp.Core` **1.21.2** (pinned in `Directory.Packages.props`).

## Tool installation

### Windows — auto-install via `MsStore.EnsureInstalled` (0.2.0+, recommended)

```csharp
readonly Tool MsStoreCli = new Tool(MsStore.EnsureInstalled());
//  ↑ downloads msstore-cli 0.3.9 to %LOCALAPPDATA%\Programs\msstore-cli on first call.
//    Idempotent — second invocation with same version is a no-op (marker file mechanic).
//    Override: MsStore.EnsureInstalled(version: "0.4.0", installDir: someAbsolutePath)
```

This replaces the manual PowerShell snippet adopters used in 0.1.0 (still shown below for posterity / when running outside Tamp). The version this satellite is tested against (`0.3.9`) is the default; pass an explicit `version` to pin elsewhere.

### Other distribution channels

- **Windows (manual)** — Microsoft's [install page](https://learn.microsoft.com/en-us/windows/apps/publish/msstore-dev-cli/install) gives `winget install "Microsoft Store Developer CLI"`. To pin an exact version instead, download the tagged release archive; for non-Tamp use the snippet is:
  ```powershell
  $dest = "$env:LOCALAPPDATA\Programs\msstore-cli"
  Invoke-WebRequest "https://github.com/microsoft/msstore-cli/releases/download/v0.3.9/MSStoreCLI-win-x64.zip" -OutFile "$env:TEMP\msstore.zip"
  Expand-Archive "$env:TEMP\msstore.zip" -DestinationPath $dest
  [Environment]::SetEnvironmentVariable("PATH", "$([Environment]::GetEnvironmentVariable('PATH','User'));$dest", "User")
  ```
  Inside a Tamp build script, prefer `MsStore.EnsureInstalled()` above.
- **macOS:** `brew install microsoft/msstore-cli/msstore-cli` or `.tar.gz` from [releases](https://github.com/microsoft/msstore-cli/releases). Then `[FromPath("msstore")] readonly Tool MsStoreCli`. Tamp does not auto-install on macOS — brew already owns this use case (per the build-chain-vs-build-tool creed).
- **Linux:** `brew install microsoft/msstore-cli/msstore-cli` or `.tar.gz`. Same Tamp-side handling as macOS — resolve via `[FromPath]` after brew-installing.

> **Pin the version.** msstore-cli is officially labeled "(preview)" and the verb surface can shift between minor versions. Pin the GitHub release tag (`v0.3.9` shown above) on Windows; on macOS / Linux the Homebrew tap has no versioned formulae, so download a tagged `.tar.gz` release to pin an exact version. CI runners should download a fixed release tag rather than `latest`. Tamp.MicrosoftStoreCli 0.4.0 defaults to msstore-cli `0.3.9` (see `MsStoreInstaller.DefaultVersion`) and its verbs were also run against 0.4.5 (see the changelog).

## Quick start — full DasBook-style ship pipeline

```csharp
using Tamp;
using Tamp.Cargo;
using Tamp.Tauri.V2;
using Tamp.Msix;
using Tamp.MicrosoftStoreCli;

class Build : TampBuild
{
    public static int Main(string[] args) => Execute<Build>(args);

    [Parameter] readonly string Version = "1.0.6";
    [Parameter] readonly string ProductId = "9P53PC5S0PHJ";  // your Partner Center app ID
    [Parameter] readonly int RolloutPercent = 25;            // 25% gradual rollout to start

    [FromPath("cargo")] readonly Tool CargoBin = null!;
    [FromPath("makeappx")] readonly Tool MakeAppx = null!;
    [FromPath("msstore")]  readonly Tool MsStoreCli = null!;
    [FromNodeModules("tauri")] readonly Tool TauriCli = null!;

    [Secret] readonly Secret PartnerCenterClientSecret = null!;

    AbsolutePath SrcTauri     => RootDirectory / "src-tauri";
    AbsolutePath ServiceCrate => RootDirectory / "dasbook-service";
    AbsolutePath StagingDir   => RootDirectory / "msix-package";
    AbsolutePath AppxManifest => StagingDir / "AppxManifest.xml";
    AbsolutePath Artifacts    => RootDirectory / "artifacts";
    AbsolutePath MsixOut      => Artifacts / $"DasBook_{Msix.NormalizeMsixVersion(Version)}_x64.msix";

    const string TargetTriple = "x86_64-pc-windows-msvc";

    Target ConfigureMsStore => _ => _
        .Description("[Publish] One-time Partner Center auth on this runner")
        .Executes(() => MsStore.Reconfigure(MsStoreCli, s => s
            .SetTenantId(Environment.GetEnvironmentVariable("PARTNER_CENTER_TENANT_ID"))
            .SetSellerId(Environment.GetEnvironmentVariable("PARTNER_CENTER_SELLER_ID"))
            .SetClientId(Environment.GetEnvironmentVariable("PARTNER_CENTER_CLIENT_ID"))
            .SetClientSecret(PartnerCenterClientSecret)));

    // ⚠️ .Before(...) is LOAD-BEARING — see "Version-stamp ordering" note below.
    Target StampVersion => _ => _
        .Before(nameof(BuildService), nameof(BuildDesktop))
        .Description("[Pack] Stamp Version across every manifest the build will embed")
        .Executes(() =>
        {
            Msix.SetAppxManifestVersion(AppxManifest, Version);
            Cargo.SetPackageVersion(ServiceCrate / "Cargo.toml", Version);
            Cargo.SetPackageVersion(SrcTauri    / "Cargo.toml", Version);
            // (Add Npm.SetVersion(NpmBin, Version) once Tamp.Npm.V10 ships the typed verb.)
        });

    Target BuildService => _ => _
        .Executes(() => Cargo.Build(CargoBin, s => s
            .SetWorkingDirectory(ServiceCrate)
            .SetRelease().SetTarget(TargetTriple).SetLocked()));

    Target StageSidecar => _ => _
        .DependsOn(nameof(BuildService))
        .Executes(() =>
        {
            var built = ServiceCrate / "target" / TargetTriple / "release" / "dasbook-service.exe";
            var sidecar = Tauri.ExternalBinPath(SrcTauri, "dasbook-service", TargetTriple);
            Directory.CreateDirectory(sidecar.Parent!.Value);
            File.Copy(built.Value, sidecar.Value, overwrite: true);
        });

    Target BuildDesktop => _ => _
        .DependsOn(nameof(StageSidecar))
        .Executes(() => Tauri.Build(TauriCli, s => s
            .AddBundles("msi", "nsis").SetTarget(TargetTriple)));

    Target StageDesktopExe => _ => _
        .DependsOn(nameof(BuildDesktop))
        .Executes(() => File.Copy(
            (SrcTauri / "target" / TargetTriple / "release" / "dasbook2.exe").Value,
            (StagingDir / "DasBook.exe").Value, overwrite: true));

    Target PackMsix => _ => _
        .DependsOn(nameof(StampVersion), nameof(StageDesktopExe))
        .Executes(() => { Directory.CreateDirectory(Artifacts.Value); return Msix.Pack(MakeAppx, s => s
            .SetSourceDirectory(StagingDir).SetOutputPackage(MsixOut)); });

    // ── The actual publish step. One Tamp target replaces the entire web-UI flow. ──
    Target PublishToStore => _ => _
        .DependsOn(nameof(ConfigureMsStore), nameof(PackMsix))
        .Description("[Publish] Submit MSIX as upgrade to Microsoft Store with gradual rollout")
        .Executes(() => MsStore.Publish(MsStoreCli, s => s
            .SetPackageFile(MsixOut)
            .SetAppId(ProductId)
            .SetPackageRolloutPercentage(RolloutPercent)));

    // Optional: bump rollout to 100% later (after monitoring crash-free %)
    Target FinalizeRollout => _ => _
        .Description("[Publish] Bump rollout to 100% — call from a separate manual run after monitoring")
        .Executes(() => MsStore.Submission.Update(MsStoreCli, s => s
            .SetProductId(ProductId)
            .SetPackage("{\"packageRollout\":{\"packageRolloutPercentage\":100}}")));
}
```

Run `dotnet tamp PublishToStore --version 1.0.6 --rolloutPercent 25` and the entire chain executes: cargo build → stage sidecar → tauri build → stage desktop exe → pack MSIX → configure auth → submit to Store. The browser tab never opens.

### Version-stamp ordering — `.Before(...)` is load-bearing

`StampVersion` must run **before** any target whose output embeds the version at compile time. For a Tauri shell, that's everything that compiles Rust: `BuildService` (the sidecar's `env!("CARGO_PKG_VERSION")` resolves at rustc time), `BuildDesktop` (`tauri build`'s inner cargo invocation does the same), and downstream packaging steps.

Without `.Before(nameof(BuildService), nameof(BuildDesktop))` on the stamp target, Tamp's scheduler is free to order it after the build branch — producing a self-inconsistent MSIX where:
- `AppxManifest.xml` says the **new** version (because `Msix.SetAppxManifestVersion` ran)
- but the embedded `dasbook2.exe` still reports the **old** version internally (because the cargo build saw `Cargo.toml` pre-stamp)

Users get an "update available" banner that never actually clears because the binary's self-reported version stays at the old number. The class of bug is silent unless someone strings-greps the produced binary.

The `.Before(...)` constraint above gates the order at the build-graph level rather than relying on declaration order or topological luck. Verify the resolved order with `dotnet tamp PublishToStore --plan` — it prints the full execution sequence without running anything. **Always plan first when you change graph ordering.**

## Verb surface

### Authentication / config

| Tamp method | msstore verb | Notes |
|---|---|---|
| `MsStore.Reconfigure(...)` | `msstore reconfigure` | Service-principal credentials. ClientSecret + CertificatePassword are `Secret`-typed so they don't leak in CommandPlan trace. Auth selectors (ClientSecret / CertificateThumbprint / CertificateFilePath) are mutually exclusive — validated at `ToCommandPlan` time. |
| `MsStore.Info(...)` | `msstore info` | Diagnostic. Useful early step in CI logs. |
| `MsStore.SetPdn(...)` | `msstore settings setpdn` | Set global Publisher Display Name. |

### Primary verb

| Tamp method | msstore verb | Notes |
|---|---|---|
| `MsStore.Publish(...)` | `msstore publish` | Submit MSIX. `PackageFile` publishes a package you built (`.msix`, `.msixbundle` or `.msixupload`, lower case); it needs an app that already has a submission. `PathOrUrl`, with `InputDirectory` if needed, publishes a project msstore recognizes. `NoCommit` for draft; `PackageRolloutPercentage` for gradual rollout (validated 0-100); `FlightId` for ring deploys. |

### Submission lifecycle (fine-grain)

`MsStore.Submission.{Status, Get, GetListingAssets, UpdateMetadata, Update, Poll, Publish, Delete}` — the canonical "get → mutate JSON → update → publish → poll" flow when you want explicit control over the submission record.

### Flights (ring deploys)

`MsStore.Flights.{List, Get, Create, Delete, Submission.*, Submission.Rollout.{Get, Update, Halt, Finalize}}` — ship a flight to insiders first, ramp rollout %, optionally halt and roll back.

### Apps directory

`MsStore.Apps.{List, Get}` — query Partner Center for the app catalog. Useful for "find the product ID by name" startup steps.

### Project init / package

`MsStore.Init(...)` / `MsStore.Package(...)` — for projects that haven't been initialized for the Store yet. Covered for completeness; for DasBook-style chains the packaging is handled upstream by `Tamp.Msix`.

### Escape hatch

`MsStore.Raw(tool, "anything", "you", "want")` — for verbs not yet typed.

## Secrets handling

`Reconfigure` accepts `Secret`-typed `ClientSecret` and `CertificatePassword`. Internally these are revealed at command-line emission time and the values are listed in the `CommandPlan.Secrets` collection so Tamp's process trace masks them in printed output. Same shape as `Tamp.AzureCli.V2`'s access-token handling.

`Tamp.MicrosoftStoreCli` was added to `Tamp.Core`'s `InternalsVisibleTo` list in 1.5.1 — but as of Tamp.Core **1.6.0** the IVT gate was retired in favor of the [TAMP004 analyzer](https://github.com/tamp-build/tamp/wiki/Tamp-Analyzers#tamp004). The wrapper's `*Settings` classes naturally fall under TAMP004's approved-context heuristic, so no special access grant is required for newer Tamp.Core versions. The package is now built against Tamp.Core 1.21.2 (see `Directory.Packages.props`).

## Mutually-exclusive option enforcement

`Reconfigure` rejects calls that set more than one cert selector — `InvalidOperationException` at `ToCommandPlan(...)` time, not after the slow tool launches. Catches the "I switched from password to thumbprint mid-edit and left both flags set" class of bug at build-graph compile time.

## CI auth setup (GitHub Actions / Azure DevOps)

The official patterns from msstore-cli's docs translate cleanly:

```yaml
# GitHub Actions — store the four values as encrypted secrets
- name: Setup Microsoft Store Developer CLI
  uses: microsoft/microsoft-store-apppublisher@v1.1

- name: Tamp ship-to-store
  env:
    PARTNER_CENTER_TENANT_ID: ${{ secrets.PARTNER_CENTER_TENANT_ID }}
    PARTNER_CENTER_SELLER_ID: ${{ secrets.PARTNER_CENTER_SELLER_ID }}
    PARTNER_CENTER_CLIENT_ID: ${{ secrets.PARTNER_CENTER_CLIENT_ID }}
    PARTNER_CENTER_CLIENT_SECRET: ${{ secrets.PARTNER_CENTER_CLIENT_SECRET }}
  run: dotnet run --project build -- PublishToStore --version ${{ github.ref_name }}
```

## Sibling packages

- [`Tamp.Cargo`](https://github.com/tamp-build/tamp-cargo) — Rust toolchain. Top of the DasBook chain.
- [`Tamp.Tauri.V2`](https://github.com/tamp-build/tamp-tauri) — Tauri 2.x desktop builds + externalBin sidecar path.
- [`Tamp.Msix`](https://github.com/tamp-build/tamp-msix) — `makeappx` + `signtool` + AppxManifest version helpers. Produces the MSIX that `MsStore.Publish` submits.

## Releasing

Releases follow the [Tamp dogfood pattern](MAINTAINERS.md): bump `<Version>` in `Directory.Build.props`, tag `v<X.Y.Z>`, GitHub Actions runs `dotnet tamp Ci` then `dotnet tamp Push`.

## Settings authoring style

Examples above use the fluent `Set*`-chain shape. Every wrapper verb also accepts a `new XxxSettings { ... }` object-init form — both produce identical `CommandPlan`s. The fluent shape stays canonical in docs and the `tamp init` template; opt into object-init scaffolding via `tamp init --settings-style=init`.

See [Build Script Authoring → Two authoring styles](https://github.com/tamp-build/tamp/wiki/Build-Script-Authoring#two-authoring-styles-for-wrapper-calls-120) on the wiki for the side-by-side comparison.

## License

MIT. See [LICENSE](LICENSE).
