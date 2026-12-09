# Library layout

This index is derived from the actual project configuration and is not authoritative;
if it disagrees, the project files and build targets win. Keep it in sync when project staging changes.

Conventions:

- List only files included in the final distribution zip.
- Use two list levels: project first, staged files second.
- Paths are relative to <GAME>/Mods/ModTek; game-root files use ../../.
- Do not use backticks or descriptions after paths.
- Supported ModTekTarget values are u2018 (retail Unity 2018.4 / Mono, net472) and u7 (Unity 7 / CoreCLR, net10.0); Unity 6 is not supported.
- Deployment is per target via `U2018DeployEnabled` / `U7DeployEnabled`; U2018 defaults to true and U7 defaults to false in CommonBase.props, and each requires its matching game directory.
- Staging is flat into lib/ for the selected target; lib/u2018/, lib/mono472/, and lib/coreclr10/ do not exist.
- Current release packaging produces ModTek.zip for U2018 only; U7 staging is opt-in for local/upstream testing.

## Common to all targets

- ModTek/ModTek.csproj
  - lib/ModTek.dll
  - lib/Newtonsoft.Json.dll
  - modtekassetbundle
  - INSTALL.md
  - LICENSE
- ModTek.Common/ModTek.Common.csproj
  - lib/ModTek.Common.dll
- ModTek.Injectors/ModTek.Injectors.csproj
  - lib/ModTek.Injectors.dll
  - lib/Mono.Cecil.dll
  - lib/Mono.Cecil.Mdb.dll
  - lib/Mono.Cecil.Pdb.dll
  - lib/Mono.Cecil.Rocks.dll
- ModTek.InjectorsTask/ModTek.InjectorsTask.csproj
  - lib/ModTek.InjectorsTask.dll
  - lib/ModTek.InjectorsTask.props
  - lib/ModTek.InjectorsTask.targets
  - lib/ModTekInjectorsTask.props
- ModTek.Preloader/ModTek.Preloader.csproj
  - lib/ModTek.Preloader.dll
  - lib/0Harmony.dll
  - lib/MonoMod.Backports.dll
  - lib/MonoMod.Core.dll
  - lib/MonoMod.Iced.dll
  - lib/MonoMod.ILHelpers.dll
  - lib/MonoMod.RuntimeDetour.dll
  - lib/MonoMod.Utils.dll
  - ../../run.sh
  - ../../battlehinge_config.ini
  - ../../winhttp.dll
  - ../../libbattlehinge.so
  - ../../libbattlehinge.dylib
- HarmonyXInterop/HarmonyXInterop/HarmonyXInterop.csproj
  - lib/HarmonyXInterop.dll
- HarmonyXInterop/Harmony109Interop/Harmony109Interop.csproj
  - lib/0Harmony109.dll
- HarmonyXInterop/Harmony12Interop/Harmony12Interop.csproj
  - lib/0Harmony12.dll
- ModTekInjector/ModTekInjector.csproj
  - Injectors/ModTekInjector.dll
- ModTekSimpleInjector/ModTekSimpleInjector.csproj
  - Injectors/ModTekSimpleInjector.dll
  - Injectors/ModTekSimpleInjector.Example.xml

## U2018 / net472 only

- ModTek.Preloader/ModTek.Preloader.csproj
  - lib/System.Reflection.Emit.dll
  - lib/System.Reflection.Emit.ILGeneration.dll
  - lib/System.Reflection.Emit.Lightweight.dll
  - lib/System.Reflection.TypeExtensions.dll
  - lib/System.ValueTuple.dll
  - lib/netstandard.dll
- ModTek.Preloader.Platform.Mono472/ModTek.Preloader.Platform.Mono472.csproj
  - lib/ModTek.Preloader.Platform.Mono472.dll

## U7 / net10.0 only

- ModTek.Preloader.Platform.CoreCLR10/ModTek.Preloader.Platform.CoreCLR10.csproj
  - lib/ModTek.Preloader.Platform.CoreCLR10.dll
