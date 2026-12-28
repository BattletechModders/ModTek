# Preloader and Injectors

- ModTek is started before the game by
  [BattleHinge](https://github.com/BATTLETECH-Unofficial-Community-Update/BattleHinge).
  BattleHinge loads early with native libraries, before the game has loaded any .NET
  assemblies, so injectors can modify the game's assemblies during loading.
- The preloader runs injectors such as `ModTekInjector`, then preloads injected assemblies
  and `ModTek.dll`.
- Preload lookup order:
  - `Mods/.modtek/AssembliesInjected/` (updated during the preloader run; each assembly
    here is force-loaded during the run)
  - `Mods/ModTek/lib/`
  - `BattleTech_Data/Managed`
  When the same assembly name is already loaded, the first one loaded wins.

## Injectors

- See [ModTekInjector](https://github.com/BattletechModders/ModTek/tree/master/ModTekInjector)
  or [RogueTechPerfFixes](https://github.com/BattletechModders/RogueTechPerfFixes) for
  examples of how an injector works.
- Only assemblies resolved and modified as an `AssemblyDefinition` are loaded into the
  game; use only the resolver interface in `Inject`.
- Injectors (`*Injector.dll`) are loaded and run in name order from `Mods/ModTek/Injectors/`.
- The preloader searches for a class named `Injector` with a
  `public static void Inject(Mono.Cecil.IAssemblyResolver resolver)` method:
  > ```csharp
  > internal static class Injector
  > {
  >   public static void Inject(Mono.Cecil.IAssemblyResolver resolver)
  >   {
  >     var game = resolver.Resolve(new AssemblyNameReference("Assembly-CSharp", null));
  >   }
  > }
  > ```
- Injectors run in their own `AppDomain` on Mono and in a collectible
  `AssemblyLoadContext` on CoreCLR. Directly loaded DLLs during injection are discarded
  after the injection phase.
- Console output is redirected into `Mods/.modtek/ModTekPreloader.log`; use
  `Console.WriteLine` or `Console.Error.WriteLine` instead of writing a logger.
- Modified assemblies are written to and loaded from
  `Mods/.modtek/AssembliesInjected/`.
- Injections are cached until inputs change, including injector assemblies and files in
  `Mods/ModTek/Injectors/`. Put injector configuration files in that folder so changing
  them invalidates the cache.
- Injector input lookup is `Mods/ModTek/lib`, then `BattleTech_Data/Managed`, in that
  order.
