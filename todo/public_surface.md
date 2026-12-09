# ModTek Public Surface

Effectively public classes declared in the current `ModTek.dll` source, regardless of `[PublicAPI]` annotations. Identified users are listed beneath each class, with links to source usage. Assembly names are inferred from project files, not verified against released binaries. The global GitHub source search is not exhaustive and some queries were rate-limited; an empty user list does not imply a class is unused.

- `ModTek.Public.NullableLogger`
  - [MechEngineer.dll](https://github.com/BattletechModders/MechEngineer/blob/b24333a34b3a799a15513707a48d703f88206f39/source/Log.cs#L1-L10)
  - [CustomComponents.dll](https://github.com/BattletechModders/CustomComponents/blob/06e15b4ead49d8325c7e697cc2404dc9e27dc677/source/CustomComponents/Log.cs#L1-L15)
  - [CustomSalvage.dll](https://github.com/BattletechModders/CustomSalvage/blob/6163c0dd5a6e2bf408874bca5b5b70539dab2caf/source/Log.cs#L1-L10)
  - [CustomFilters.dll](https://github.com/BattletechModders/CustomFilters/blob/38564b9bd058fb722d5729b90a86a67948df9caa/source/Log.cs#L1-L9)
  - [LewdableTanks.dll](https://github.com/BattletechModders/LewdableTanks/blob/1e890d25e2b6d45983115cdf1d2036703141626b/source/Log.cs#L1-L10)
  - [IRTweaks.dll](https://github.com/BattletechModders/IRTweaks/blob/a1ff1c3a12f624d43645abf94188f95d42bc87f9/IRTweaks/IRTweaks/ModInit.cs#L5-L21)
  - [IRBTModUtils.dll](https://github.com/BattletechModders/IRBTModUtils/blob/4441fae0821d79608b874b8424a56702b5b04cee/IRBTModUtils/IRBTModUtils/ModInit.cs#L1-L19)
  - [StrategicOperations.dll](https://github.com/BattletechModders/StrategicOperations/blob/f27d5610cb31d93541d2880c9674e3ff480be52e/StrategicOperations/StrategicOperations/Mod.cs#L1-L16)
- `ModTek.ModTek`
  - [DBGSkirmishMechList.dll](https://github.com/BattletechModders/CustomAmmoCategories/blob/2243aed1ad98d2352fe2a8337c1167cf5315f63c/DBGSkirmishMechList/Core.cs#L305-L313)
  - [CustomLocalization.dll](https://github.com/BattletechModders/CustomLocalization/blob/3e4ba3bb9910ab6c311e897b09cd06c82f34c804/CustomLocalization/Core.cs#L1111-L1115)
  - [CustomPrewarm.dll](https://github.com/CMiSSioN/CustomPrewarm/blob/57a176a922a907ec84612649e3c900c0ceb8fc1e/CustomPrewarm/PrewarmAll.cs#L1224-L1236)
  - [CustomVoices.dll](https://github.com/CMiSSioN/CustomVoices/blob/de2d1defaae01cf2ad42db4a62ad58c44334566e/CustomVoices/Core.cs), uses `soundBanks`.
- `ModTek.PreloaderAPI`
  - [CustomPrewarm.dll](https://github.com/CMiSSioN/CustomPrewarm/blob/57a176a922a907ec84612649e3c900c0ceb8fc1e/CustomPrewarm/PrewarmAll.cs#L1224-L1236), accessed through reflection.
- `ModTek.ModDefEx`
  - [DBGSkirmishMechList.dll](https://github.com/BattletechModders/CustomAmmoCategories/blob/2243aed1ad98d2352fe2a8337c1167cf5315f63c/DBGSkirmishMechList/Core.cs#L309-L317), inferred from the type of `allModDefs` values.
- `ModTek.ModEntry`
  - [DBGSkirmishMechList.dll](https://github.com/BattletechModders/CustomAmmoCategories/blob/2243aed1ad98d2352fe2a8337c1167cf5315f63c/DBGSkirmishMechList/Core.cs#L313-L317), inferred from the type of `ModDefEx.Manifest` entries.
- `ModTek.ModDefEx.RequestAtBattleStart`
- `ModTek.DataAddendumEntry`
- `ModTek.SoundBankDef`
  - [CustomVoices.dll](https://github.com/CMiSSioN/CustomVoices/blob/de2d1defaae01cf2ad42db4a62ad58c44334566e/CustomVoices/Core.cs), uses sound bank definitions.
- `ModTek.SoundBanksProcessHelper`
- `ModTek.Public.BTRL`
- `ModTek.Public.CustomResources`
- `ModTek.Public.FilePaths`
- `ModTek.Features.Manifest.CacheKey`

Other public types: `ModTek.SoundBankType` (enum) and `ModTek.Public.NullableLogger.ILevel` (interface). This is a source-level type list, not a binary metadata or public-member inventory.
