# Preloader and Injectors

> **Note**
> TODO finalize

- Preloader uses [BattleHinge](https://github.com/BATTLETECH-Unofficial-Community-Update/BattleHinge) to run itself; BattleHinge uses native libraries (`winhttp.dll` on Windows, `libbattlehinge.so` / `libbattlehinge.dylib` on Linux/macOS) to load so early that the game hasn't loaded any .NET assemblies yet.
  It reads `doorstop_config.ini` (and Doorstop env overrides in `run.sh`) for drop-in configuration compatibility.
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

- `Mods/ModTek/lib/`: shared assemblies loaded on both runtimes. This includes assemblies targeting `netstandard2.0` and `net472` that are compatible with the CoreCLR runtime.
- `Mods/ModTek/lib/mono472/`: assemblies that only run on Unity Mono (`.NET Framework 4.7.2` API) or are not needed on CoreCLR (including Unity Mono's `netstandard.dll` facade; `doorstop_config.ini` `dll_search_path_override` points BattleHinge here on Mono).
- `Mods/ModTek/lib/coreclr10/`: assemblies that only run on `.NET 10` CoreCLR (Unity 7).

