using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using BattleTech;

namespace ModTek.Features.Manifest.MDD;

internal sealed class MDDBCacheIndexer
{
    private readonly HashSet<CacheKey> IgnoredItems = new();
    private readonly Stopwatch sw = new();

    internal void AddToNotIndexable(ModEntry entry)
    {
        if (!BTConstants.MDDBTypes.Contains(entry.Type))
        {
            return;
        }

        IgnoredItems.Add(new CacheKey(entry));
    }

    internal bool IsIgnored(VersionManifestEntry entry)
    {
        return IgnoredItems.Contains(new CacheKey(entry));
    }

    internal static string[] PrefetchJson(IReadOnlyList<(CacheKey Key, VersionManifestEntry Entry)> entries)
    {
        var texts = new string[entries.Count];
        Parallel.For(0, entries.Count, index =>
        {
            var entry = entries[index].Entry;
            if (!string.IsNullOrEmpty(entry.AssetBundleName))
            {
                return;
            }
            try
            {
                _ = entry.GetUpdatedOnForTracking();
                texts[index] = File.ReadAllText(entry.FilePath);
            }
            catch (Exception)
            {
                // ModsManifest.GetText tries again below and logs the error
            }
        });
        return texts;
    }

    internal bool TryIndex(VersionManifestEntry entry, string prefetchedJson, out CacheKey key)
    {
        key = new CacheKey(entry);
        var json = prefetchedJson ?? ModsManifest.GetText(entry);
        if (json == null)
        {
            Log.Main.Info?.Log($"MDDBCache: Error trying to get json for {entry.ToShortString()}");
            return false;
        }

        sw.Start();
        try
        {
            Log.Main.Info?.Log($"MDDBCache: Indexing {entry.ToShortString()}");
            MDDBIndexer.InstantiateResourceAndUpdateMDDB(entry, json);
            return true;
        }
        catch (Exception e)
        {
            // keep it out of the cache, so indexing is tried again on the next start,
            // e.g. a contract fails as long as the mod adding its contract type doesn't load
            Log.Main.Info?.Log($"MDDBCache: Exception when indexing {entry.ToShortString()}", e);
            return false;
        }
        finally
        {
            sw.Stop();
            Log.Main.Info?.LogIfSlow(sw, "InstantiateResourceAndUpdateMDDB", 10000); // every 10s log total and reset
        }
    }
}
