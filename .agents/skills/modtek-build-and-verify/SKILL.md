---
name: modtek-build-and-verify
description: Building ModTek, checking a PR, or claiming done/passing? STOP. Load first — verify with fresh evidence.
---

# ModTek Build and Verification

Do not claim a change compiles, passes, or fixes a bug from memory or an earlier run before your last edit. If `gbrain` is available, check recent build/PR lessons first; otherwise use [CONTRIBUTE.md](../../doc/CONTRIBUTE.md#building-and-verifying) directly.

## Checklist

1. **Build cleanly after the last edit** into a temporary staging folder per `doc/CONTRIBUTE.md` (`dotnet build ModTek.slnx --configuration Release -p:BattleTechGameDir=<staging-dir> --no-incremental`) so live game folders stay untouched.
2. **Check outputs and working tree:** verify expected assemblies (`Mods/ModTek/lib/`, `Mods/ModTek/Injectors/`, `doorstop_config.ini`, `winhttp.dll`) landed in staging, and run `git diff -U0` + `git status` to ensure no local `Directory.Build.props`, machine paths, or accidental UTF-8 BOM churn on untouched line 1s.
3. **Match runtime claims to actual execution:**
   - Compilation alone proves syntax/references only — state compiler exit code and warning count.
   - If runtime behavior was tested with an offline script or MSBuild task (not the game), label it `offline-verified` with exact scope.
   - Never claim a BattleTech startup/mod-load fix without a live launch checking `Mods/.modtek/` logs.
