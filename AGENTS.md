# Project guidance

Helpful shortcuts:
- Development setup and conventions: [Development Guide](doc/DEVELOPMENT_GUIDE.md).
- Contribution requirements, including AI code acceptance: [Contributing](doc/CONTRIBUTE.md).
- Startup, assembly loading, and injectors: [Preloader and Injectors](doc/PRELOADER.md).
- Mod formats and other documentation: [README](README.md#topics).

## AI rules

- Stay concise and to the point.
- Format of AI written text in PRs, like comments and thread-replies:
  ```markdown
  <AI-generated comment or review text.>

  <sub>by 🤖 <AI service name></sub>
  ```
- Reply directly to applicable threads and questions,
  even if an independent summary comment is made.
- Commits containing AI-assisted changes must include a GitHub co-author trailer in the commit message:
  ```text
  Co-authored-by: <name> <email>
  ```
  Use the AI service's co-author identity and an email associated with its GitHub account when available.

## Architecture & Code Discipline

- **Separate runtimes cleanly behind interfaces:** Keep `ModTek.Preloader.Platform.Mono472` Mono-only and `Platform.CoreCLR10` CoreCLR-only — never leave CLR/runtime `if/else` or `Type.GetType(...)` probes in shared or platform code. Route runtime differences through explicit abstractions (`IPreloaderPlatform`, `IInjectorAssemblyLoader`) rather than circumstantial checks or optional callbacks.
- **Avoid static mutable state and singletons:** Prefer instance classes with `readonly` dependencies passed via constructors/factories over `static` caches and idempotent `Install()` guards.
- **Group shared context:** When several helpers take the same state (such as `platformLibDirectory`), consider owning it in a policy/config object rather than threading it through static calls.
- **Keep `#if` and fallbacks minimal:** Do not introduce speculative guards, dead compatibility code, or style regressions (e.g. reverting `var` or `.Values` loops). Keep small `#if` blocks inline until divergence justifies an interface + separate implementations.
- **Inspect runtime state dynamically:** Capture host state at runtime (e.g. `AppDomain.CurrentDomain.GetAssemblies()` before entering an isolated `AppDomain`/ALC) instead of maintaining hardcoded exclusion lists.

## Build, Dependencies & Runtime Layout

- **Central package management:** Pin all NuGet versions (including transitive overrides via `CentralPackageTransitivePinningEnabled`) in `Directory.Packages.props` instead of duplicating `<PackageReference>`s across `.csproj` files.
- **Preserve IDE Mono BCL resolution:** Always keep `DisableImplicitFrameworkReferences=true` on `net472` projects and resolve Mono BCL (`mscorlib`, `System`, `System.Core`) directly from `BattleTech_Data\Managed` (including in CI reference bundles) so IDEs and builds use Mono's actual assemblies rather than substituting `Microsoft.NETFramework.ReferenceAssemblies`.
- **Derive versions from git tags:** Let `GitVersion.MsBuild` derive versions from tags; do not commit `GitVersion.yml` `next-version` pins.
- **Keep `ModTek.Common` minimal:** Never pull game/mod assemblies or heavy dependencies into `ModTek.Common` or `ModTek.Preloader`, which run before injectors and shims execute.
- **Respect `Mods/ModTek/lib/` split and copy layout:** Keep shared libs in `lib/`, Mono-only overrides (`dll_search_path_override`, before `Managed/`) in `lib/mono472/`, post-`Managed/` fallbacks (`dll_search_path_fallback`, e.g. `netstandard.dll` 2.0 for Unity 2018.4) in `lib/mono472/fallback/`, and CoreCLR-only libs in `lib/coreclr10/`. Update the copy-layout table in [Preloader and Injectors](doc/PRELOADER.md#build-output-copy-layout) whenever project outputs change.

## CI & Downstream Compatibility

- `.github/workflows/mod-builder.yml` is imported directly by downstream mods (`BattletechModders/MechEngineer`, `CustomComponents`, `CustomFilters`).
- Never break or change defaults of existing workflow inputs, secrets (`MANAGED_ARCHIVE_URL`, `MANAGED_ARCHIVE_PW`), or `BATTLETECH_DIR` staging; statically verify any `mod-builder.yml` edit against those repositories' `.github/workflows/ci.yml` files before committing.

## Scripts, Style & Docs

- **Formatting:** Follow `.editorconfig` and `format.sh`; use `nameof(...)` instead of string literals, `.Values` / pattern matching over verbose boilerplate, and simple ordered candidate lists (`first match wins`).
- **POSIX launcher (`run.sh`):** Keep it minimal. Never re-parse `doorstop_config.ini` in bash/awk when the native loader reads it in C, use bare library names in Linux `LD_PRELOAD` (alongside `LD_LIBRARY_PATH`), and `export DYLD_INSERT_LIBRARIES` directly on macOS (passing `-e DYLD_INSERT_LIBRARIES=...` only for Rosetta `arch -x86_64`).
- **Scoped docs:** Keep each document strictly about its own component (`doc/PRELOADER.md` documents Preloader and `lib/` layout, not native bootstrapper internals); link out to external tools instead of duplicating their docs.
