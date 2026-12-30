# Shimmers

Shimmers are preloader plugins that modify assembly metadata with Mono.Cecil before an assembly is loaded.
They are loaded once at preloader startup, then invoked for each assembly that goes through the shim step.
Injectors remain a separate pre-game phase; see [Injectors](INJECTORS.md).

> **Shimmers are not permanent solutions.** They are quick compatibility fixes for DLLs whose authors have not
> fixed the issue themselves. Prefer fixing the source and shipping a corrected DLL; use a shimmer only as a
> temporary workaround until that fix is available.

## ModTek shimmers examples

ModTek comes with shimmers projects that also act as example projects:

- [`ModTek.Preloader.HarmonyShimmer.dll`](../ModTek.Preloader.HarmonyShimmer/Shimmer.cs) (Mono and CoreCLR):
  preloads supported Harmony shim assemblies and relinks legacy Harmony references for dlls that werent yet updated.
- [`ModTek.Preloader.Platform.CoreCLR10.CompatShimmer.dll`](../ModTek.Preloader.Platform.CoreCLR10.CompatShimmer/Shimmer.cs)
  (CoreCLR deployment only): adds `IgnoresAccessChecksTo` and applies CoreCLR metadata compatibility rewrites to mod
  assemblies that require it.

## Writing a shimmer

- Target .NET Standard 2.0 and use only Mono.Cecil and the BCL where possible.
  - Shimmers run in the preloader/default context and stay loaded; there is no special AppDomain or collectible
    `AssemblyLoadContext` that unloads dlls.
    Loading more dlls than required will lead to other shims not able to modify those dlls.
- Name the DLL `*Shimmer.dll` and provide a type named `Shimmer` with:
  ```csharp
  public static bool Shim(Mono.Cecil.AssemblyDefinition assembly)
  ```
- Return `true` only when the assembly definition was changed. Shimmers are invoked in filename order.
- Optionally provide `public static void Initialize()` for startup setup; standard `Assembly.Load` resolves through the preloader (`ModTek/lib` first).
- If Cecil needs to resolve references while rewriting, use `assembly.MainModule.AssemblyResolver`; the preloader
  attaches a resolver with the game and mod search paths.
- Write progress with `Console.WriteLine`/`Console.Error.WriteLine`; output is redirected into
  `Mods/.modtek/ModTekPreloader.log` with the shimmer assembly name prefixed.
- Shimmers are installed in `Mods/ModTek/Shimmers/` and need to be named `*Shimmer.dll`.
