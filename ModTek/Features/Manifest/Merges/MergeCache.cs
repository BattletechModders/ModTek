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

    private sealed class PendingMergeWork
    {
        internal CacheKey Key;
        internal MergeCacheEntry QueuedEntry;
        internal VersionManifestEntry ManifestEntry;
        internal bool WasOutdated;
        internal string PreloadedBundleContent;
        internal bool HasBundleContent;
        internal bool Succeeded;
        internal Exception ReadError;
        internal Exception MergeError;
    }

    // runs on worker threads
    private static void RunMerge(PendingMergeWork work)
    {
        if (work.ManifestEntry == null)
        {
            work.MergeError = new InvalidOperationException("No manifest entry to merge into");
            return;
        }

        var content = work.PreloadedBundleContent;
        if (!work.HasBundleContent)
        {
            try
            {
                content = File.ReadAllText(work.ManifestEntry.FilePath);
            }
            catch (Exception e)
            {
                work.ReadError = e;
                return;
            }
        }

        if (content == null)
        {
            return;
        }

        try
        {
            work.QueuedEntry.Merge(content);
            work.Succeeded = true;
        }
        catch (Exception e)
        {
            work.MergeError = e;
        }
    }

    private void CacheRemove(CacheKey key, MergeCacheEntry cacheEntry)
    {
        SetHasChangedAndRemoveIndex();
        CachedMerges.Remove(key);
        try
        {
            File.Delete(cacheEntry.CachedAbsolutePath);
        }
        catch (Exception e)
        {
            Log.Main.Info?.Log($"MergeCache: Error when deleting cached file for {key}", e);
        }
    }

    internal IEnumerable<ProgressReport> BuildCache()
    {
        var sliderText = "Building Merge Cache";
        yield return new ProgressReport(0, sliderText, "", true);

        var pending = new List<PendingMergeWork>();
        foreach (var kv in QueuedMerges.OrderBy(kv => kv.Key.Type).ThenBy(kv => kv.Key.Id))
        {
            var key = kv.Key;
            var queuedEntry = kv.Value;

            if (CachedMerges.TryGetValue(key, out var cachedEntry))
            {
                cachedEntry.CacheHit = true;
                if (cachedEntry.Equals(queuedEntry) && File.Exists(cachedEntry.CachedAbsolutePath))
                {
                    continue;
                }

                pending.Add(new PendingMergeWork
                {
                    Key = key,
                    QueuedEntry = queuedEntry,
                    WasOutdated = true
                });
            }
            else
            {
                pending.Add(new PendingMergeWork
                {
                    Key = key,
                    QueuedEntry = queuedEntry,
                    WasOutdated = false
                });
            }
        }

        if (pending.Count > 0)
        {
            // AssetBundle.LoadAsset must run on Unity's main thread; file-backed merges run across worker threads.
            foreach (var work in pending)
            {
                work.ManifestEntry = BetterBTRL.Instance.EntryByIDAndType(work.Key.Id, work.Key.Type);
                if (work.ManifestEntry != null && !string.IsNullOrEmpty(work.ManifestEntry.AssetBundleName))
                {
                    work.HasBundleContent = true;
                    work.PreloadedBundleContent = ModsManifest.GetText(work.ManifestEntry);
                }
            }

            yield return new ProgressReport(0.5f, sliderText, $"Merging {pending.Count} file(s)", true);
            Parallel.ForEach(pending, RunMerge);

            foreach (var work in pending)
            {
                Log.Main.Info?.Log(
                    work.WasOutdated
                        ? $"MergeCache: {work.Key} outdated in cache."
                        : $"MergeCache: {work.Key} missing in cache."
                );

                if (work.ReadError != null)
                {
                    Log.Main.Warning?.Log($"\t\tCan't read file at path {work.ManifestEntry.FilePath}", work.ReadError);
                }

                if (work.Succeeded)
                {
                    // Only store the cache entry after Merge succeeded so a failing merge is retried and never points to stale output.
                    SetHasChangedAndRemoveIndex();
                    CachedMerges[work.Key] = work.QueuedEntry;
                }
                else
                {
                    if (work.MergeError != null)
                    {
                        Log.Main.Info?.Log($"MergeCache: Couldn't merge {work.Key} as {work.QueuedEntry}", work.MergeError);
                    }
                    if (CachedMerges.Remove(work.Key))
                    {
                        SetHasChangedAndRemoveIndex();
                    }
                }
            }
        }

        yield return new ProgressReport(1, sliderText, "Cleaning up", true);

        // find entries that shouldn't be in cache (anymore)
        foreach (var kv in CachedMerges.ToList())
        {
            var key = kv.Key;
            var cachedEntry = kv.Value;
            if (cachedEntry.CacheHit)
            {
                continue;
            }

            Log.Main.Info?.Log($"MergeCache: {key} left over in cache.");
            CacheRemove(kv.Key, kv.Value);
        }

        yield return new ProgressReport(1, sliderText, "Saving cache index", true);
        Save();

        // add merges to the manifest, always only overriding entries that are loaded by the game
        foreach (var kv in CachedMerges)
        {
            var key = kv.Key;
            var entry = kv.Value;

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
}
