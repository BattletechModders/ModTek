# Preloader and Injectors

> **Note**
> TODO finalize

- Preloader uses [BattleHinge](https://github.com/BATTLETECH-Unofficial-Community-Update/BattleHinge) to run itself; BattleHinge uses native libraries to load so early that the game hasn't loaded any .NET assemblies yet.
  That way injectors can modify the game's .NET assemblies as part of the loading process instead of the user having to do it.
- Runs injectors, e.g. ModTekInjector injects ModTek.
- UnityDoorstop also makes it easy to override or add assemblies. Just put them into `Mods/ModTek/AssembliesOverride`.
- UnityDoorstop also sets env variables to find the managed directory.
- Load order of assemblies
  -  `BATTLETECH/Mods/.modtek/AssembliesInjected/` (directory updated during Preloader run, each assembly in here was already force loaded during the run)
  -  `BATTLETECH/Mods/ModTek/AssembliesOverride/` (doorstop settings to allow updating libs from the managed folder)
  -  `BATTLETECH/Mods/ModTek/` (doorstop adds this since it loads Preloader from here)
  -  `BATTLETECH/BattleTech_Data/Managed` (or the equivalent directory based on platform, should never be modified)

## Injectors

> **Note**
> TODO finalize

- See [ModTekInjector](https://github.com/BattletechModders/ModTek/blob/master/ModTekInjector/ModTekInjector.csproj)
  or [RogueTechPerfFixesInjector](https://github.com/BattletechModders/RogueTechPerfFixes/blob/master/RogueTechPerfFixesInjector/RogueTechPerfFixesInjector.csproj)
  on how an injector works.
- Only assemblies resolved and modified as a AssemblyDefinition will be loaded into the game, make sure to only use the resolver interface in the Inject method.
- Injectors are loaded and run in the order of their names from `Mods/ModTek/Injectors/`.
- The preloader searches for a class named `Injector` with a `public static void Inject` method, that then will be called with a parameter of type `Mono.Cecil.IAssemblyResolver`.
  > ```
  > internal static class Injector
  > {
  >   public static void Inject(Mono.Cecil.IAssemblyResolver resolver)
  >   {
  >     var game = resolver.Resolve(new AssemblyNameReference("Assembly-CSharp", null));
  >   }
  > }
  > ```
- Injectors run in their own `AppDomain` on .NET Framework/Mono and in a collectible `AssemblyLoadContext` on .NET/CoreCLR. All directly loaded dlls (via Assembly.Load or due to reference in Assembly) during the injection phase will be lost.
- Console output is redirected into `Mods/.modtek/ModTekPreloader.log`, use `Console.WriteLine` or `Console.Error.WriteLine` instead of writing a logger.
- Modified assemblies (that were resolved earlier via the resolver) are then written to and loaded from `Mods/.modtek/AssembliesInjected/`.
- Injections are cached unless the inputs changed, that includes injector assemblies themselves and any files in `Mods/ModTek/Injectors/`.
  Add configuration files for injectors in that folder, so any time a user changes an injector setting, the cache gets invalidated.

## Runtime Library Layout

`Mods/ModTek/lib/` is split into shared libraries plus one subdirectory per target runtime:

- `Mods/ModTek/lib/`: shared assemblies loaded on both runtimes (`netstandard2.0` preloader/injector assemblies and `net472` assemblies compatible with CoreCLR).
- `Mods/ModTek/lib/mono472/`: assemblies that only run on Unity Mono (`.NET Framework 4.7.2` API) or are not needed on CoreCLR. BattleHinge prepends this via `dll_search_path_override` so ModTek's copies override `Managed/`.
- `Mods/ModTek/lib/mono472/fallback/`: fallback assemblies appended **after** `Managed/` via `dll_search_path_fallback`. Holds Unity 2018.4's `netstandard.dll` (2.0) facade so retail falls through to it while Unity 6+ Mono uses its own `Managed/netstandard.dll` (2.1) without being shadowed.
- `Mods/ModTek/lib/coreclr10/`: assemblies that only run on `.NET 10` CoreCLR (Unity 7).

**Why Mono sets `dll_search_path_override` to `lib/mono472/` instead of `lib/`:** Mono probes `assemblies_path` (`dll_search_path_override` -> `BattleTech_Data/Managed/` -> `dll_search_path_fallback`) **before** raising `AppDomain.AssemblyResolve`. Both retail 2018.4 and Unity 6 ship `0Harmony.dll` (`1.2.0.1`) inside `BattleTech_Data/Managed/`, so pointing `dll_search_path_override` at `lib/` would let `Managed/0Harmony.dll` (or any other colliding runtime dependency in `Managed/`) shadow `lib/mono472/` before `Mono472AssemblyResolver` ever runs. Keeping `lib/mono472/` in `dll_search_path_override` gives runtime dependencies precedence over `Managed/`, while `lib/` holds only ModTek/HarmonyInterop assemblies that do not exist in `Managed/`, so resolving `lib/` through `Mono472AssemblyResolver` (`AppDomain.AssemblyResolve`) is safe without multi-folder override support.

### Build Output Copy Layout

| Project | Copied Build Outputs | Target Directory |
|---|---|---|
| `ModTek.Preloader` | BattleHinge native binaries (`winhttp.dll`, `libbattlehinge.*`), `run.sh`, `doorstop_config.ini` | Game root (`$(BattleTechGameDir)/`) |
| `ModTek.Preloader` | `ModTek.Preloader.dll` + dependencies (e.g. `Mono.Cecil*`) | `Mods/ModTek/lib/` |
| `ModTek.Common`, `ModTek.Injectors`, `ModTek.InjectorsTask`, `ModTek` | Project DLLs (and `Newtonsoft.Json` where referenced) | `Mods/ModTek/lib/` (`ModTek` also copies `modtekassetbundle`, `INSTALL.md`, `LICENSE` to `Mods/ModTek/`) |
| `HarmonyXInterop` (`HarmonyXInterop`, `Harmony109Interop`, `Harmony12Interop`) | Shim DLLs (`HarmonyXInterop.dll`, `0Harmony109.dll`, `0Harmony12.dll`) | `Mods/ModTek/lib/` |
| `ModTek.Preloader.Platform.Mono472` | Adapter DLL + Mono `HarmonyX` / `MonoMod.*` / `Mono.Cecil*` dependencies | `Mods/ModTek/lib/mono472/` |
| `ModTek.Preloader.Platform.Mono472` (`NetStandardFetch`) | Unity Mono `netstandard.dll` (2.0) facade | `Mods/ModTek/lib/mono472/fallback/` |
| `ModTek.Preloader.Platform.CoreCLR10` | Adapter DLL + CoreCLR `HarmonyX` / `MonoMod.*` / `Mono.Cecil*` dependencies | `Mods/ModTek/lib/coreclr10/` |
| `ModTekInjector`, `ModTekSimpleInjector` | Injector DLLs (and `ModTekSimpleInjector.Example.xml`) | `Mods/ModTek/Injectors/` |

