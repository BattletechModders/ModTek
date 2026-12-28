# Injector DLL analysis

How this file was made:

- Sparse-cloned `ModTek/Injectors` from the repos below.
- Read each DLL's `TargetFrameworkAttribute` and `AssemblyReferences` metadata with `System.Reflection.Metadata`.
- Ignored assembly versions and dynamic Cecil loads.
- Grouped DLLs by framework, then identical reference names.

Repos checked:

- https://github.com/BattletechModders/RogueTech
- https://github.com/BattleTech-Advanced-3062/BattleTech-Advanced

- .NETFramework,Version=v4.7.2
  - Mono.Cecil; mscorlib; System.Core
    - AbilifierEffectDataInjector.dll
    - StatisticEffectDataInjector.dll
  - Mono.Cecil; mscorlib; System; System.Core
    - ComponentRefInjector.dll
  - Mono.Cecil; mscorlib; System
    - CustomUnitsInjector.dll
  - Mono.Cecil; mscorlib
    - RtoInjector.dll
  - Mono.Cecil; Mono.Cecil.Rocks; mscorlib; System; System.Core
    - SalvageDefInjector.dll
    - StrategicOperationsInjector.dll
- .NETStandard,Version=v2.0
  - Mono.Cecil; netstandard
    - ModTekInjector.dll
  - Mono.Cecil; Mono.Cecil.Rocks; MonoMod.Backports; netstandard
    - ModTekSimpleInjector.dll
  - Mono.Cecil; Mono.Cecil.Rocks; netstandard
    - RogueTechPerfFixesInjector.dll
