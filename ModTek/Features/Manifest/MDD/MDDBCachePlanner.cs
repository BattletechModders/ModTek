using System;
using System.Collections.Generic;
using System.Linq;
using BattleTech;
using ModTek.Features.Manifest.BTRL;

namespace ModTek.Features.Manifest.MDD;

internal static class MDDBCachePlanner
{
    internal static MDDBCachePlan Plan(
        IReadOnlyDictionary<CacheKey, FileVersionTuple> cachedItems,
        Func<VersionManifestEntry, bool> isIgnored,
        bool addendumsNeedRebuild
    )
    {
        var plan = new MDDBCachePlan { NeedsRebuild = addendumsNeedRebuild };
        var seenKeys = new HashSet<CacheKey>();
        var dirty = new List<VersionManifestEntry>();

        foreach (var entry in EnumerateManifestEntries())
        {
            if (isIgnored(entry))
            {
                continue;
            }

            var key = new CacheKey(entry);
            if (cachedItems.TryGetValue(key, out var cached))
            {
                if (!cached.Contains(entry))
                {
                    Log.Main.Info?.Log($"MDDBCache: {key} outdated in cache.");
                    plan.KeysToRemove.Add(key);
                    dirty.Add(entry);
                }
                else
                {
                    seenKeys.Add(key);
                }
            }
            else if (!entry.IsVanillaOrDlc())
            {
                Log.Main.Info?.Log($"MDDBCache: {key} missing in cache.");
                dirty.Add(entry);
            }
        }

        plan.EntriesToIndex = dirty.Select(entry => (new CacheKey(entry), entry)).ToList();

        foreach (var key in cachedItems.Keys)
        {
            if (!seenKeys.Contains(key) && !plan.KeysToRemove.Contains(key))
            {
                Log.Main.Info?.Log($"MDDBCache: {key} left over in cache.");
                plan.NeedsRebuild = true;
                break;
            }
        }

        if (plan.NeedsRebuild)
        {
            Log.Main.Info?.Log("MDDBCache: Rebuilding.");
            plan.KeysToRemove.Clear();
            plan.EntriesToIndex = GatherAllModResources(isIgnored);
        }

        return plan;
    }

    private static IEnumerable<VersionManifestEntry> EnumerateManifestEntries()
    {
        return BTConstants.MDDBTypes
            .OrderBy(x => x)
            .SelectMany(type => BetterBTRL.Instance.AllEntriesOfType(type).OrderBy(x => x.Id));
    }

    private static List<(CacheKey Key, VersionManifestEntry Entry)> GatherAllModResources(Func<VersionManifestEntry, bool> isIgnored)
    {
        var list = new List<(CacheKey, VersionManifestEntry)>();
        var seenKeys = new HashSet<CacheKey>();
        foreach (var entry in EnumerateManifestEntries())
        {
            if (entry.IsVanillaOrDlc() || isIgnored(entry))
            {
                continue;
            }

            var key = new CacheKey(entry);
            if (seenKeys.Add(key))
            {
                list.Add((key, entry));
            }
        }
        return list;
    }
}
