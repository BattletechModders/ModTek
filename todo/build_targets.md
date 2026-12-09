# Build Targets

Build target needs to cover:
- Pre-installed Unity runtime with .NET libraries
- Pre-installed .NET runtime with some .NET assemblies
- Bundled .NET assemblies (e.g. netstandard.dll for unity2018)
- Pre-installed third-party assemblies (e.g. Newtonsoft.Json v10, Harmony v1)
- Builded third-party assemblies (e.g. Newtonsoft.Json v13, HarmonyX)

Example targets:
- u2018: Unity 2018 + Mono .NET Framework 4.7.2 + preinstalled Newtonsoft.Json v10 + HarmonyX net45 or netstandard
- u6: Unity 6 + Mono .NET Framework 4.8 + bundled Newtonsoft.Json v13 + HarmonyX netstandard
- u7: Unity 7 + CoreCLR .NET 10 + bundled Netwonsoft.Json v13 + HarmonyX netstandard

Different integration variants:
- Compile time using seperate csproj with different TargetFramework
- Compile time using constants, different builds have if/else within code.
- Dynamic check to select a precompile dll (ModTek.Preloader.Platform.* projects/dlls)
- Dynamic check and reflection to execute code that works
- Shims that provide old API with new dlls (facades)
- Shims that bridge behavior but still require caller-dll rewrites (Harmony1->X)

Examples:
- Newtonsoft.Json v10 vs v13 has build differences that need differentiation in ModTek.
  - Currently as target build constants with if/else
    - this is not ideal
       1. use adapter csproj dll that can be dynamically loaded as required. avoids 2 modteks. but requires 3 extra dlls (1 holding interface, 2 holding dlls)
       2. mybe make switch based on newtonsoft not unity version
- HarmonyX (+ MonoMod):
  - HarmonyX alredy support various different environments, so ModTek only need to support one HarmonyX version from an API perspective.
  - However HarmonyX still has a netstandard version and a .NET Framework version.
  - Harmony v1 mods are supported via shims that wrap calls to HarmonyX.
- netstandard:
  - is preinstalled for u6 and u7 via ucu
  - missing for u2018 therefore bundled for that case

Currently the whole thing is not poperly implemented, there are many issues:

The current dlls setup does not really reflect all needs,
it only covers a subsets, e.g. newtonsoft v13 is not realy implemetned,
and already requires a workaround (fallback):
- lib/ - Shared DLLs and target-specific `ModTek.dll`
- lib/mono472/ - Mono adapter and dependencies; probed before game Managed/
- lib/mono472/fallback/ - Mono facade; probed after game Managed/. Used for netstandard but not for Unity6/.NET F 4.8
- lib/coreclr10/ - CoreCLR adapter and dependencies

Issue is that currently doesnt allow us to have a single modtek.zip
We would need ModTek.dll per target if we keep compile constants inside.

current idea, includes loading precedence:
- ModTek/lib/u2018/ - bundled for: u2018, net472
- ModTek/lib/u6/ - bundled for: u6, net48
- ModTek/lib/u7/ - bundled for: u7, net10
- ModTek/lib/ - shared DLLs, stored once.
- $Manged/ - target .NET folder with assemblies
- ModTek/lib/u2018/fallback/ - Unity 2018 netstandard.dll fallback

issue, we should avoid copy/pasting the exact same libs between those folders.
another issue, since ModTek.dll also contains a public API.
similar to how the modules work, there must be facade that works.
Mods reference ModTek.dll with its path,
so keep one shared DLL with a stable public API
and delegate version-specific behavior to runtime-selected adapters.

but how would modtek know what newtonsoft json code to use?
2 modtek.dll per newtonsoft is complicated
dll adapters is the only viable way right? how to choose?

dll sources:
- prexists on target
- bundled via zip
  - built in repo
  - copied dll(s) from other repo

Introduce ModTek.Platform contract assembly and ModTek.Platfom.* platform specific implementations. Can be used for newtonsoft.json v10 vs v13

## Proposed Projects

- ModTek.csproj (existing): one shared ModTek.dll and mod-facing public API; uses the platform abstraction.
- ModTek.Platform.csproj (new): abstraction for platform-specific behavior, including JSONPath operations.
- ModTek.Platform.*.csproj (new): platform implementations, including the appropriate Newtonsoft JSONPath behavior.
- ModTek.Preloader and ModTek.Preloader.Platform.* (existing): select and run the Mono or CoreCLR preloader.

ModTek and the implementations reference the platform abstraction. Newtonsoft.Json can be used directly from ModTek.dll if API compatible, only if not compatible
should specific usages be moved in a compact way.
Since only one parameter is the cause, having an abstraction
for all methods that differ due to parameter would make
sense.

Do not expose Newtonsoft types in ModTek's public API or the platform contract. Internalize `ModDefEx.Settings`
and the public API used only by DBGSkirmishMechList, based on `public_surface.md`.
Verify version binding and CoreCLR access to publicized Newtonsoft internals. The TextMeshPro API also has a
compile-time Unity difference; moving JSONPath alone does not establish that one ModTek.dll works everywhere.

## BattleHinge

BattleHinge already distinguishes the runtimes and supports the Mono fallback path, but cannot select u6 by Unity version. Unity version: there are strings in the executable on Linux for 2018 and in player so when downloading edtior.
and on windwos the player.dll has the version number.
- Keep the Mono `netstandard.dll` fallback after Managed and the current shimmed/injected/override behavior.
- Verify whether existing CoreCLR and Mono probing, preloader and injector resolution provide the required precedence.
  The intended layout may need adjustment to work with the existing configuration and hooks.

important is that one or multiple dirs with overrides can be
provided, same for fallback dirs.

BattleHinge ini corecrl/mono dll override and fallback replacement (debug etc can stay as is)::

```ini
[AssemblyPaths]
# Detect Unity version string in executable or player `.so` using regex: \d{4,}\.\d{1,}\.\d+[a-z]\d+
# For each mode, use the most specific matching key: major.minor.patch, major.minor, then major.
# An empty value means no paths for that mode; an absent key falls back to the less specific key.
# Search override paths left to right, then game Managed, then fallback paths left to right.
# Paths are relative to the game directory; separate multiple paths with commas.
2018.override = Mods/ModTek/lib/u2018, Mods/ModTek/lib
2018.fallback = Mods/ModTek/lib/u2018/fallback
6000.override = Mods/ModTek/lib/u6, Mods/ModTek/lib
6000.fallback =
7000.override = Mods/ModTek/lib/u7, Mods/ModTek/lib
7000.fallback =

# Optional example: override only Unity 2018.4.2f1's paths for this mode.
# 2018.4.2f1.override = Mods/ModTek/lib/2018.4.2f1, Mods/ModTek/lib/2018, Mods/ModTek/lib
```

## Implementation List

- Produce one multi-target ZIP and retain u2018, u6 and u7 support.
- Keep one shared ModTek.dll with a stable public API; reorganize existing version-specific implementations behind adapters.
- Document the existing and proposed csprojs and their responsibilities, including the Newtonsoft adapter contract.
- Use the existing BattleHinge runtime selection and configuration where possible.
- Implement the proposed loading precedence consistently across BattleHinge, preloader and injector resolution.
- Identify DLL sources, references and available verification environments as needed during implementation.
