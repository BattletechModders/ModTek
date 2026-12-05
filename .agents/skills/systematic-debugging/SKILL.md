---
name: systematic-debugging
description: Any bug, build failure, injector error, or mod load issue? STOP. Load first — prove root cause before fixing.
---

# Systematic Debugging in ModTek

Never apply speculative patches or work around broken assumptions before isolating the root cause. If `gbrain` is available, query for the failing assembly/error first; otherwise use `doc/LOGGING.md` and `git log`.

## Phase 1: Inspect the Primary Artifact First

| Failure stage | Primary evidence |
|---|---|
| Compile / MSBuild / `InjectorsTask` | Exact `dotnet build` diagnostics and target framework (`Common*.props`) |
| Doorstop / early Preloader | `Mods/.modtek/ModTekPreloader.log` and `doorstop_config.ini` |
| Injectors / `AssemblyCache` | `Mods/.modtek/ModTekInjectorRunner.log` and `Mods/.modtek/AssembliesInjected/_Manifest.csv` |
| Harmony shim / patching | `Mods/.modtek/HarmonyFileLog.log` and `Mods/.modtek/AssembliesShimmed/_Manifest.csv` |
| In-game mod load / JSON merge | `Mods/.modtek/battletech_log.txt`, `Mods/.modtek/assemblies_loaded.log`, and `.modtek/AssembliesLoaded/` (`doc/DEVELOPMENT_GUIDE.md`) |

## Phase 2: Reproduce and Fix Root Cause

1. Read the full exception/inner stack trace and note exact assembly/AppDomain boundaries or stale cache manifests.
2. Build the smallest reproducer (targeted build or isolated reflection/Cecil test) before editing code; delete or bump stale `.modtek/` caches when testing cache changes.
3. Verify with `modtek-build-and-verify`. If two fix attempts fail, **stop editing**, re-read the full log and loaded assembly list, and challenge your root-cause hypothesis before a third attempt.
