using System.Collections.Generic;
using System.Diagnostics;
using BattleTech.Data;
using ModTek.Common.Utils;

namespace ModTek.Features.Manifest.BTRL;

internal class BetterCPI
{
    private ContentPackIndex GamePackIndex;
    private Dictionary<string, string> BaseResourceMap = new();
    private readonly Dictionary<string, string> ModsResourceMap = new(); // resourceId, contentPackName
    private readonly Dictionary<string, string> ModsTypeMap = new(); // resourceId, resourceType
    internal bool AllContentPacksOwned; // used to speed up checks and helps during merging/indexing

    // called on ownership changes
    internal void TryFinalizeDataLoad(ContentPackIndex packIndex, Dictionary<string, string> resourceMap)
    {
        BaseResourceMap = resourceMap;
        GamePackIndex = packIndex;
        var allContentPacksLoaded = packIndex.AllContentPacksLoaded();
        AllContentPacksOwned = allContentPacksLoaded && packIndex.AreContactPacksOwned(packIndex.GetAllLoadedContentPackIds());
        if (allContentPacksLoaded)
        {
            var ownedContentPacks = packIndex.GetOwnedContentPacks();
            Log.Main.Info?.LogIf(ownedContentPacks.Count > 0, "Owned content packs: " + ownedContentPacks.AsTextList());
        }
    }

    internal void TrackModEntry(ModEntry modEntry)
    {
        ModsResourceMap[modEntry.Id] = modEntry.RequiredContentPack;
        ModsTypeMap[modEntry.Id] = modEntry.Type;
    }

    internal bool IsResourceOwned(string resourceId)
    {
        if (string.IsNullOrEmpty(resourceId))
        {
            return false;
        }

        if (AllContentPacksOwned)
        {
            return true;
        }

        // make sure vanilla checks have precedence
        if (BaseResourceMap.TryGetValue(resourceId, out var brmContentPackName))
        {
            return IsContentPackOwned(brmContentPackName);
        }

        if (ModsResourceMap.TryGetValue(resourceId, out var mrmContentPackName))
        {
            return IsContentPackOwned(mrmContentPackName);
        }

        return true;
    }

    // dynamically check if the content pack is still owned or not (allows changing it while the game runs)
    private bool IsContentPackOwned(string contentPackName)
    {
        return GamePackIndex != null && GamePackIndex.IsContentPackOwned(contentPackName, strict: true);
    }

    internal void PatchMDD(ContentPackIndex packIndex)
    {
        var sw = new Stopwatch();
        sw.Start();
        Log.Main.Debug?.Log("PatchMDD for content pack items added by mods.");
        foreach (var kv in ModsResourceMap)
        {
            var resourceId = kv.Key;
            var contentPackName = kv.Value;

            // filter out vanilla resources, those are already set and ModTek shouldn't override vanilla data
            if (BaseResourceMap.ContainsKey(resourceId))
            {
                continue;
            }

            var resourceType = ModsTypeMap[kv.Key];
            MetadataDatabase.Instance.UpdateContentPackItem(resourceType, resourceId, contentPackName);
        }
        sw.Stop();
        Log.Main.Debug?.LogIfSlow(sw, "BetterCPI.PatchMDD");
    }
}