# Build Targets

## Requirements

- Ship one ZIP for Unity 2018/Mono (`u2018`), Unity 6/Mono (`u6`) and Unity 7/CoreCLR (`u7`).
- Keep one shared `ModTek.dll` with a stable mod-facing API. Use target-specific implementations where APIs differ; review compatibility before removing existing public Newtonsoft types.
- Select exact dependency variants per Unity target. Share identical assemblies where possible without compromising target isolation.
- Build game-target code against game-bundled runtime and game assemblies, not .NET targeting packs or reference assemblies.
- Use a single source of truth for target-assembly selection and precedence in both the game and MSBuild; preserve overrides, injection and shim behavior.
- Dependencies executing in the preloader or MSBuild must also be compatible with that host, independently of the game target.
- BattleHinge must not be a requirement, as without BattleHinge it should still work.

## Target Solution

```text
Mods/ModTek/
  AssembliesOverride/  # user-provided replacement assemblies
  lib/
    ModTek.dll                       # shared game-facing assembly and public API
    ModTek.Preloader.dll             # shared netstandard2.0 preloader
    ModTek.Preloader.Platform.Mono472.dll    # preloader implementation for u2018 and u6
    ModTek.Preloader.Platform.CoreCLR10.dll  # preloader implementation for u7
    Mono.Cecil.dll                   # shared netstandard2.0 injector dependency
    ...                              # other shared dependencies
    u2018/                           # Unity 2018-specific dependencies
      preloader-facades/             # netstandard.dll needed before preloader startup
    u6/                              # Unity 6-specific dependencies
    u7/                              # Unity 7-specific dependencies
```

**Target versus host:** The injector reads and modifies assemblies for the selected game target, but the injector and Cecil themselves execute in the host process. For example, a CoreCLR MSBuild host can process a Unity 2018 Mono game: the game inputs must be for u2018, while the executing dependencies must work on CoreCLR. They need not be the same DLL variants.

The only game targets are `u2018`, `u6` and `u7`. The host is either that game's preloader or a build environment such as `net11`, which is not a game target. The obsolete `mono472` and `coreclr10` categories have been removed.

The shared preloader implementations are staged in `lib/`; their target runtime dependencies are staged in `lib/u2018`, `lib/u6` or `lib/u7`. MSBuild loads shared host-compatible dependencies from `lib/` and does not load a game preloader implementation.

E.g. Mono.Cecil netstandard is staged in shared `lib/` and passed an isolated injector test on Unity 2018 Mono, a CoreCLR host and .NET 11 MSBuild.

BattleHinge configuration makes the missing `netstandard.dll` facade available to Unity 2018 before preloader startup; it is not the source of ModTek's dependency selection. The MSBuild injector path does not require BattleHinge.

The target differences include Newtonsoft JSONPath (v10 versus v13) and TextMeshPro word wrapping (Unity 2018 versus Unity 6/7).

## Open Work

1. Build one shared `ModTek.dll`, preserving public API compatibility:
   - Put compatibility interfaces in `ModTek.Compatibility` and select implementations at runtime.
   - For JSONPath, use `ModTek.Compatibility.JsonPath.Newtonsoft10` and `ModTek.Compatibility.JsonPath.Newtonsoft13`, built against the real dependency assemblies.
2. Complete the combined ZIP build with all target inputs and shared dependencies, avoiding unnecessary duplication.
3. Make u7 game-target builds use game-bundled runtime assemblies instead of allowing .NET targeting-pack references.


new stuff that needs to be added to above:
1. u6 can be removed, so we only have u2018 and u7
2. we have a lot of .props files, do we really need that many? i think the hierarchy and reuse is wrong anyway.
3. the DisableImplicitFrameworkReferences is bad for corecrl / u7, since then assemblies need to be all listed and coreclr has a too large list
4. the AssemblySearchPaths are also strange, we only need to point to game/unity dlls in addition to .NET assemblies
   (that are alos in the game files soo dont include other)

