using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using BattleTech;
using ModTek.Common.Utils;
using ModTek.Features.Manifest.BTRL;
using ModTek.Misc;
using ModTek.UI;
using CacheDB = System.Collections.Generic.Dictionary<ModTek.Features.Manifest.CacheKey, ModTek.Features.Manifest.Merges.MergeCacheEntry>;
using CacheKeyValue = System.Collections.Generic.KeyValuePair<ModTek.Features.Manifest.CacheKey, ModTek.Features.Manifest.Merges.MergeCacheEntry>;

namespace ModTek.Features.Manifest.Merges;

internal class MergeCache
{
    private static string PersistentDirPath => FilePaths.MergeCacheDirectory;
    private readonly string PersistentFilePath;

    private readonly CacheDB CachedMerges; // stuff in here was merged
    private readonly CacheDB QueuedMerges = new(); // stuff in here has merges queued

    private bool hasChanges;
    private void SetHasChangedAndRemoveIndex()
    {
        if (!hasChanges) // remove existing cache on first invalidation
        {
            hasChanges = true;
            File.Delete(PersistentFilePath);
        }
    }

    internal MergeCache()
    {
        PersistentFilePath = Path.Combine(PersistentDirPath, "merge_cache.json");

        if (File.Exists(PersistentFilePath))
        {
            try
            {
                CachedMerges = ModTekCacheStorage.ReadFrom<List<CacheKeyValue>>(PersistentFilePath)
                    .ToDictionary(kv => kv.Key, kv => kv.Value);
                Log.Main.Info?.Log("MergeCache: Loaded.");
                return;
            }
            catch (Exception e)
            {
                Log.Main.Info?.Log("MergeCache: Loading merge cache failed.", e);
            }
        }

        FileUtils.CleanDirectory(PersistentDirPath);

        // create a new one if it doesn't exist or couldn't be added'
        Log.Main.Info?.Log("MergeCache: Rebuilding cache.");
        CachedMerges = new CacheDB();
    }

    private readonly Stopwatch saveSW = new();
    internal void Save()
    {
        try
        {
            saveSW.Restart();
            if (!hasChanges)
            {
                Log.Main.Info?.Log("MergeCache: No changes detected, skipping save.");
                return;
            }

            ModTekCacheStorage.WriteTo(CachedMerges.ToList(), PersistentFilePath);
            Log.Main.Info?.Log($"MergeCache: Saved to {PersistentFilePath}.");
            hasChanges = false;
        }
        catch (Exception e)
        {
            Log.Main.Info?.Log($"MergeCache: Couldn't write to {PersistentFilePath}", e);
        }
        finally
        {
            saveSW.Stop();
            Log.Main.Info?.LogIfSlow(saveSW);
        }
    }

    internal void AddModEntry(ModEntry entry)
    {
        var manifestEntry = BetterBTRL.Instance.EntryByIDAndType(entry.Id, entry.Type);
        if (manifestEntry == null)
        {
            Log.Main.Warning?.Log($"Can't find resource for merging into {entry.ToShortString()}");
            return;
        }

        var key = new CacheKey(entry);
        if (!QueuedMerges.TryGetValue(key, out var temp))
        {
            temp = new MergeCacheEntry(manifestEntry);
            QueuedMerges[key] = temp;
        }
        temp.Add(entry);
    }

    internal void ClearQueuedMergesForEntryIfApplicable(ModEntry entry)
    {
        var key = new CacheKey(entry);

        if (ModTek.Config.ReplaceResetsMerges)
        {
            if (QueuedMerges.Remove(key))
            {
                Log.Main.Warning?.Log($"Queued merges already exists for {entry.ToShortString()}, removing them.");
            }
        }
        else
        {
            if (QueuedMerges.ContainsKey(key))
            {
                Log.Main.Warning?.Log($"Queued merges already exists for {entry.ToShortString()}, keeping them around.");
            }
        }
    }

    private void CacheRemove(CacheKey key, MergeCacheEntry cacheEntry)
    {
        if (CachedMerges.Remove(key))
        {
            SetHasChangedAndRemoveIndex();
        }

        try
        {
            File.Delete(cacheEntry.CachedAbsolutePath);
        }
        catch (Exception e)
        {
            Log.Main.Info?.Log($"MergeCache: Error when deleting cached file for {key}", e);
        }
    }

    private record struct MergeTarget(
        CacheKey Key,
        MergeCacheEntry Entry,
        VersionManifestEntry Target,
        bool WasCached
    )
    {
        public bool Succeeded;
    }

    internal IEnumerable<ProgressReport> BuildCache()
    {
        var sliderText = "Building Merge Cache";
        yield return new ProgressReport(0, sliderText, "", true);

        var queuedTargets = new List<MergeTarget>();
        foreach (var (key, queuedEntry) in QueuedMerges.OrderBy(kv => kv.Key.Type).ThenBy(kv => kv.Key.Id))
        {
            var wasCached = CachedMerges.TryGetValue(key, out var cachedEntry);
            if (wasCached)
            {
                cachedEntry.IsReferenced = true;
                // check if existing entry equals queued entry and the cached merged file still exists
                if (cachedEntry.Equals(queuedEntry) && File.Exists(cachedEntry.CachedAbsolutePath))
                {
                    continue;
                }
            }

            var target = BetterBTRL.Instance.EntryByIDAndType(key.Id, key.Type);
            queuedTargets.Add(new MergeTarget(key, queuedEntry, target, wasCached));
        }

        var mergeTargets = queuedTargets.ToArray();
        if (mergeTargets.Length > 0)
        {
            yield return new ProgressReport(0.5f, sliderText, $"Merging {mergeTargets.Length} file(s)", true);

            RunMerges(mergeTargets);

            for (var index = 0; index < mergeTargets.Length; index++)
            {
                ref var mergeTarget = ref mergeTargets[index];
                var (key, entry, _, _) = mergeTarget;
                if (mergeTarget.Succeeded)
                {
                    SetHasChangedAndRemoveIndex();
                    CachedMerges[key] = entry;
                }
                else
                {
                    // avoid stale entry
                    CacheRemove(key, entry);
                }
            }
        }

        yield return new ProgressReport(1, sliderText, "Cleaning up", true);

        // find entries that shouldn't be in cache (anymore)
        foreach (var (key, cachedEntry) in CachedMerges.Where(kv => !kv.Value.IsReferenced).ToList())
        {
            Log.Main.Info?.Log($"MergeCache: {key} left over in cache.");
            CacheRemove(key, cachedEntry);
        }

        yield return new ProgressReport(1, sliderText, "Saving cache index", true);
        Save();

        // add merges to the manifest, always only overriding entries that are loaded by the game
        foreach (var (key, entry) in CachedMerges)
        {
            var manifestEntry = new VersionManifestEntry(
                key.Id,
                entry.CachedAbsolutePath,
                key.Type,
                entry.CachedUpdatedOn,
                "1"
            );
            BetterBTRL.Instance.AddMergeManifestEntry(manifestEntry);
        }
    }

    private static void RunMerges(MergeTarget[] mergeTargets)
    {
        // AssetBundle.LoadAsset must run on Unity's main thread; file-backed merges run across worker threads.
        var preloadedBundleContents = new string[mergeTargets.Length];
        for (var index = 0; index < mergeTargets.Length; index++)
        {
            var target = mergeTargets[index].Target;
            if (!string.IsNullOrEmpty(target?.AssetBundleName))
            {
                preloadedBundleContents[index] = ModsManifest.GetText(target);
            }
        }

        Parallel.For(0, mergeTargets.Length, RuntimeUtils.DefaultParallelOptionsForIO(), index =>
        {
            ref var mergeTarget = ref mergeTargets[index];
            var (key, entry, target, wasCached) = mergeTarget;
            Log.Main.Info?.Log($"MergeCache: {key} {(wasCached ? "outdated" : "missing")} in cache.");
            if (target == null)
            {
                Log.Main.Info?.Log($"MergeCache: Couldn't merge {key} as {entry}", new InvalidOperationException("No manifest entry to merge into"));
                return;
            }

            string content;
            if (!string.IsNullOrEmpty(target.AssetBundleName))
            {
                content = preloadedBundleContents[index];
            }
            else
            {
                try
                {
                    content = File.ReadAllText(target.FilePath);
                }
                catch (Exception e)
                {
                    Log.Main.Warning?.Log($"\t\tCan't read file at path {target.FilePath}", e);
                    return;
                }
            }
            if (content == null)
            {
                return;
            }

            try
            {
                entry.Merge(content);
                entry.IsReferenced = true;
                mergeTarget.Succeeded = true;
            }
            catch (Exception e)
            {
                Log.Main.Info?.Log($"MergeCache: Couldn't merge {key} as {entry}", e);
            }
        });
    }
}
