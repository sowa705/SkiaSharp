# Independent Vulkan NuGet CI

`.github/workflows/vulkan-nuget.yml` builds this fork entirely in GitHub Actions.
It does not depend on upstream Azure Pipelines, artifact feeds, signing services
or an upstream merge. It follows
[ChaseNet2](https://github.com/sowa705/ChaseNet2/blob/master/.github/workflows/dotnet.yml):
`Sowa705.*` package IDs. Publishing uses NuGet.org trusted publishing (OIDC)
instead of ChaseNet2's long-lived API key.

## Artifacts and platforms

| Package | Contents |
| --- | --- |
| `Sowa705.SkiaSharp` | Original `SkiaSharp.dll`; automatically depends on all three fork native packages. |
| `Sowa705.SkiaSharp.NativeAssets.Win32` | `win-x64`, `win-arm64` |
| `Sowa705.SkiaSharp.NativeAssets.Linux` | `linux-x64`, `linux-arm64` (glibc, requires fontconfig) |
| `Sowa705.SkiaSharp.NativeAssets.macOS` | `osx-arm64` only, macOS 12+ native minimum |
| `Sowa705.SkiaSharp.Vulkan.Silk.NET` | Original typed Silk.NET adapter; depends on the fork core. |

Managed libraries target `netstandard2.0`, `net6.0`, and `net10.0`. This also lets
net8/net9 applications consume the applicable asset. Package IDs change;
assembly names, C# namespaces, and the C ABI do not. Do not reference the official
and fork managed packages together. Libraries whose NuGet dependencies hard-code
the official IDs need their dependency graph adjusted to use this package family.
No x86, Intel macOS, Android, iOS, musl/Alpine, or HarfBuzz packages are built by
this focused workflow.

For a fast consumer-only retry, manually dispatch with `test_run_id` pointing to
a successful pack run and `test_version` set to its exact artifact version.
This restores that run's packages from this repository and runs all five consumer
jobs. Native builds, repacking and publishing stay disabled in this mode, even
if the publish input is selected.

Each build gets a unique prerelease version from `scripts/VERSIONS.txt` and
`vulkan.<GitHub run number>.<run attempt>`, e.g. `4.157.0-vulkan.12.1`.
Native and managed packages always use the same version. The opt-in
`SkiaSharpForkPackages=true` keeps upstream package IDs and payload rules intact
for ordinary builds.

## Pipeline

1. Five native build jobs check out the pinned Skia commit and compile Vulkan
   from source. Windows uses VS2026's x64 toolchain to build both architectures.
   Linux uses the repository's glibc cross-compilation Docker images. macOS
   builds ARM64 on the Xcode 27 runner.
2. The pack job collects all five binaries and uses `scripts/fork/pack-vulkan.sh`.
   A verifier checks actual PE/ELF/Mach-O architecture headers, every packaged
   native binary's SHA-256, managed TFMs/XML docs, versions, and the dependency
   graph. Missing or extra native RIDs fail the build.
3. Five consumer jobs restore only the built packages plus public dependencies
   and execute on the corresponding architecture. They check transitive native
   deployment, compiled Vulkan entry points, the typed adapter, and a raster
   readback. These checks need no display or GPU. The laptop demo supplies the
   separate windowed Vulkan validation; CI does not claim hosted GPU validation.
4. Successful packages are downloadable as a workflow artifact. Tagged
   `vulkan-*` builds or manual dispatch with `publish=true` publish to NuGet.org
   only after all consumer jobs pass. Ordinary branch/PR builds never publish.

## Enable publishing

Create a NuGet.org trusted publishing policy with these exact values:

| Setting | Value |
| --- | --- |
| Repository owner | `sowa705` |
| Repository | `SkiaSharp` |
| Workflow file | `vulkan-nuget.yml` (filename only) |
| Environment | `nuget` |
| Package pattern | `Sowa705.SkiaSharp*` |
| Scope | Push new packages and package versions |

The GitHub environment `nuget` has been created. Only the publish job receives
`id-token: write`; `NuGet/login@v1` exchanges that identity for a temporary push
key immediately before uploading. The NuGet username defaults to `sowa705`,
matching the ChaseNet2 package owner; an optional `NUGET_USER` Actions variable
can override it. No `NUGET_KEY` secret is required.

See [NuGet trusted publishing](https://learn.microsoft.com/en-us/nuget/nuget-org/trusted-publishing).

Once the workflow is on the default branch, run **Vulkan NuGet** from Actions
with **publish** selected, or push a `vulkan-*` tag at the desired commit. Tags
select a release run; the package version remains the generated prerelease
version above. There is no stable-version publishing mode yet.

Consumers then need only NuGet.org:

```sh
dotnet add package Sowa705.SkiaSharp --version <artifact-version>
# Optional typed Vulkan adapter:
dotnet add package Sowa705.SkiaSharp.Vulkan.Silk.NET --version <artifact-version>
```

MoltenVK/KosmicKrisp, the Vulkan loader, and a window host are application/runtime
dependencies. They are not bundled in these native Skia packages. The demo's
presentation helper likewise remains demo-local.

## Build options

- **GitHub CI (implemented):** focused fork packages for the five requested
  runtimes, tested as installed packages and ready for NuGet.org publishing.
- **Local packaging:** stage real native binaries under
  `output/fork-native/<rid>/`, then run
  `scripts/fork/pack-vulkan.sh vulkan.local`. Output is
  `output/nugets-vulkan-fork/`. The script refuses partial architecture sets.
- **Full upstream package matrix:** the original `dotnet cake --target=nuget`
  route remains available. It builds the broader platform/view package family
  and requires the corresponding workloads/native inputs; it is unnecessary for
  this standalone fork distribution.
- **GitHub Packages instead of NuGet.org:** the same artifacts could be pushed
  using `GITHUB_TOKEN` and `packages:write`, but consumers need GitHub registry
  authentication. NuGet.org matches the public ChaseNet2 setup and avoids that
  consumer configuration.

The source build is mandatory: downloading upstream native artifacts would
replace the macOS Vulkan build with upstream's backend configuration.
