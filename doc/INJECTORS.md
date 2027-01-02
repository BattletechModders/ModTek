# Injectors

ModTek is started before the game by
[BattleHinge](https://github.com/BATTLETECH-Unofficial-Community-Update/BattleHinge),
which loads early with native libraries before the game has loaded any .NET assemblies.
This lets the preloader run injectors such as `ModTekInjector` to modify the game's
assemblies during loading, and then preload the injected assemblies and `ModTek.dll`.

Preload lookup order, the first assembly load with the same name wins:
  - `Mods/.modtek/AssembliesInjected/` (updated during the preloader run; each assembly
    here is force-loaded during the run)
  - `Mods/ModTek/lib/`
  - `BattleTech_Data/Managed`

## ModTekSimpleInjector

`ModTekSimpleInjector` lets you add fields and enum constants, or clear readonly on existing
  fields, with XML instead of having to write and build your own injector dlls.

- Place a copy of the [ModTekSimpleInjector.Example.xml](../ModTekSimpleInjector/ModTekSimpleInjector.Example.xml)
  next to `ModTekSimpleInjector.dll` named `ModTekSimpleInjector.<YourMod>.xml`.
- Modify it so it injects fields you need. Existing readonly fields can be made writable with
  `<ModifyField ... Writable="true" />`.

## ModTekNoInliningInjector

`CoreClrNoInliningHarmonyAttributeScanner` reads `HarmonyPatch` attributes from mods to prevent CoreCLR inlining,
but not all harmonypatches are detected, e.g. due to TargetMethod dynamic patch targeting.

`ModTekNoInliningInjector` applies `NoInlining` and `AggressiveOptimization` to configured
game methods before load, so CoreCLR tiered compilation and inlining do not drop their
Harmony patches when the existing HarmonyPatch prescanner cannot cover the target.

- Configuration files are named `ModTekNoInliningInjector.<anything>.xml` and live next
  to `ModTekNoInliningInjector.dll`. Any number of files may be used, so mods and packs
  can ship their own configs; all files are processed in sorted order and entries accumulate.
  Duplicate or overlapping targets are harmless. Optional `Comment` is shown in the injector log.
- `ToType` is a Mono.Cecil type name, e.g. `HBS.Data.DictionaryStore`1` or `Namespace.Outer/Inner`.
  `InAssembly` is required, e.g. `Assembly-CSharp`. `Name` is the optional method name; when omitted,
  all methods with a body on the type receive NoInlining.
  > ```xml
  > <ModTekNoInliningInjector>
  >   <NoInliningTarget InAssembly="Assembly-CSharp" ToType="HBS.Data.DictionaryStore`1" />
  >   <NoInliningTarget InAssembly="Assembly-CSharp"
  >     ToType="BattleTech.Assetbundles.AssetBundleManager"
  >     Name="GetAssetFromBundle" />
  > </ModTekNoInliningInjector>
  > ```

## Writing your own injector

If the simple injector is not good enough, you can write your own injectors.

Examples:
- ModTek itself uses [ModTekInjector](https://github.com/BattletechModders/ModTek/tree/master/ModTekInjector)
  to inject itself into the game process.
- [RogueTechPerfFixes](https://github.com/BattletechModders/RogueTechPerfFixes) also has an injector
  that injects itself during the CI/CD build and adds more complicated use cases.

Knowhow:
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
  `Mods/ModTek/Injectors/`. Put injector configuration files in that folder named
  `{injector-dll-name}.*` so changing them invalidates the cache.
- Injector input lookup is `Mods/ModTek/lib`, then `BattleTech_Data/Managed`, in that
  order.
