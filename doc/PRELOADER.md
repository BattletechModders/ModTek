# Preloader and Injectors

> **Note**
> TODO finalize

- Preloader uses UnityDoorstop to run itself, UnityDoorstop uses native libraries to load so early that the game didn't even load any .NET assemblies.
  That way injectors now can modify the games .NET assemblies as part of the loading process, instead of the user having to do it.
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

- `Mods/ModTek/lib/`: shared assemblies loaded on both runtimes. This includes `netstandard2.0` preloader/injector assemblies as well as `net472` assemblies (such as `ModTek.dll`, `0Harmony12.dll`, `0Harmony109.dll`, and `HarmonyXInterop.dll`) whose APIs work on both Unity Mono and Unity 7 CoreCLR, including through supported shims or fallbacks.
- `Mods/ModTek/lib/mono472/`: Unity Mono targeting the `.NET Framework 4.7.2` API (`mono472` is Unity Mono, not generic Microsoft .NET Framework). Holds `ModTek.Preloader.Platform.Mono472.dll` and Mono-specific dependencies including Unity Mono's `netstandard.dll` facade (`doorstop_config.ini` points `dll_search_path_override` here so Mono resolves `netstandard.dll` during bootstrap, and `Mono472AssemblyResolver` probes `mono472/` before shared `lib/`).
- `Mods/ModTek/lib/coreclr10/`: `.NET 10` CoreCLR (Unity 7) platform adapter (`ModTek.Preloader.Platform.CoreCLR10.dll`) and CoreCLR builds of `0Harmony`, `Mono.Cecil`, and `MonoMod.*`, without Mono's `netstandard.dll` facade.

