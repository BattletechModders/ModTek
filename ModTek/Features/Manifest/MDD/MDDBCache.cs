using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using BattleTech;
using BattleTech.Data;
using ModTek.Common.Utils;
using ModTek.Features.CustomResources;
using ModTek.Features.CustomTags;
using ModTek.Features.Manifest.BTRL;
using ModTek.Features.Manifest.Mods;
using ModTek.Misc;
using ModTek.UI;
using CacheDB = System.Collections.Generic.Dictionary<ModTek.Features.Manifest.CacheKey, ModTek.Features.Manifest.FileVersionTuple>;
using CacheKeyValue = System.Collections.Generic.KeyValuePair<ModTek.Features.Manifest.CacheKey, ModTek.Features.Manifest.FileVersionTuple>;

namespace ModTek.Features.Manifest.MDD;

internal class MDDBCache
{
    private const string DataAddendumCacheType = "ModTek:DataAddendum";
    private static readonly DateTime FailedAddendumTime = DateTime.MinValue;
    private static string PersistentDirPath => FilePaths.MDDBCacheDirectory;
    private readonly string PersistentFilePath;

    private static string MDDBPath => FilePaths.MDDBPath;
    private static string ModMDDBPath => FilePaths.ModMDDBPath;

    private CacheDB CachedItems { get; }
    internal static bool SaveMDDB;

    private bool hasChanges;
    private void SetHasChangedAndRemoveIndex()
    {
        if (!hasChanges) // remove existing cache on first invalidation
        {
            hasChanges = true;
            File.Delete(PersistentFilePath);
        }
    }

    internal MDDBCache()
    {
        PersistentFilePath = Path.Combine(PersistentDirPath, "database_cache.json");

        if (File.Exists(PersistentFilePath) && File.Exists(ModMDDBPath))
        {
            try
            {
                var cacheFile = ModTekCacheStorage.ReadFrom<MDDBCacheFile>(PersistentFilePath);
                if (cacheFile.Version == MDDBCacheFile.CurrentVersion)
                {
                    CachedItems = cacheFile.Items.ToDictionary(kv => kv.Key, kv => kv.Value);
                    MetadataDatabase.ReloadFromDisk();
                    Log.Main.Info?.Log("MDDBCache: Loaded.");
                    return;
                }
            }
            catch (Exception e)
            {
                Log.Main.Info?.Log("MDDBCache: Loading db cache failed -- will rebuild it.", e);
            }
        }

        CachedItems = new CacheDB();
        Reset();
    }

    private void Reset()
    {
        FileUtils.CleanDirectory(PersistentDirPath);

        File.Copy(MDDBPath, ModMDDBPath);

        // create a new one if it doesn't exist or couldn't be added
        Log.Main.Info?.Log("MDDBCache: Copying over DB and rebuilding cache.");
        CachedItems.Clear();
        MetadataDatabase.ReloadFromDisk();
        CustomTagFeature.ApplyMissingIndexes();
        SaveMDDB = true;
    }

    private readonly Stopwatch saveSW = new();
    internal void Save()
    {
        try
        {
            saveSW.Restart();
            if (!hasChanges && !SaveMDDB)
            {
                Log.Main.Info?.Log("MDDBCache: No changes detected, skipping save.");
                return;
            }

            MetadataDatabase.SaveMDDToPath();
            SaveMDDB = false;
            Log.Main.Info?.Log("MDDBCache: Saved MDD.");

            if (hasChanges)
            {
                ModTekCacheStorage.WriteTo(new MDDBCacheFile { Items = CachedItems.ToList() }, PersistentFilePath);
                Log.Main.Info?.Log($"MDDBCache: Saved to {PersistentFilePath}.");
                hasChanges = false;
            }
        }
        catch (Exception e)
        {
            Log.Main.Info?.Log($"MDDBCache: Couldn't write mddb cache to {PersistentFilePath}", e);
        }
        finally
        {
            saveSW.Stop();
            Log.Main.Info?.LogIfSlow(saveSW);
        }
    }

    private readonly Stopwatch sw = new();
    internal void CacheUpdate(VersionManifestEntry entry)
    {
        CacheUpdateCore(entry, prefetchedJson: null, hasPrefetchedJson: false);
    }

    private void CacheUpdateCore(VersionManifestEntry entry, string prefetchedJson, bool hasPrefetchedJson)
    {
        if (IsIgnored(entry, out var key))
        {
            return;
        }

        var json = hasPrefetchedJson ? prefetchedJson : ModsManifest.GetText(entry);
        if (json == null)
        {
            Log.Main.Info?.Log($"MDDBCache: Error trying to get json for {entry.ToShortString()}");
            return;
        }

        sw.Start();
        try
        {
            Log.Main.Info?.Log($"MDDBCache: Indexing {entry.ToShortString()}");
            MDDBIndexer.InstantiateResourceAndUpdateMDDB(entry, json);
            if (!entry.IsVanillaOrDlc())
            {
                SetHasChangedAndRemoveIndex();
                CachedItems[key] = FileVersionTuple.From(entry);
            }
        }
        catch (Exception e)
        {
            // keep it out of the cache, so indexing is tried again on the next start,
            // e.g. a contract fails as long as the mod adding its contract type doesn't load
            if (CachedItems.Remove(key))
            {
                SetHasChangedAndRemoveIndex();
            }
            Log.Main.Info?.Log($"MDDBCache: Exception when indexing {entry.ToShortString()}", e);
        }
        sw.Stop();
        Log.Main.Info?.LogIfSlow(sw, "InstantiateResourceAndUpdateMDDB", 10000); // every 10s log total and reset
    }

    private readonly HashSet<CacheKey> IgnoredItems = new();

    internal void AddToNotIndexable(ModEntry entry)
    {
        if (!BTConstants.MDDBTypes.Contains(entry.Type))
        {
            return;
        }

        var key = new CacheKey(entry);
        IgnoredItems.Add(key);
    }

    private bool IsIgnored(VersionManifestEntry entry, out CacheKey key)
    {
        key = new CacheKey(entry);
        return IgnoredItems.Contains(key);
    }

    private static List<(CacheKey Key, FileVersionTuple Tuple, DataAddendumEntry Entry)> GatherCurrentDataAddendums()
    {
        var list = new List<(CacheKey, FileVersionTuple, DataAddendumEntry)>();
        var index = 0;
        foreach (var modDef in ModDefsDatabase.ModsInLoadOrder())
        {
            foreach (var addendum in modDef.DataAddendumEntries)
            {
                var fullPath = Path.GetFullPath(Path.Combine(modDef.Directory, addendum.Path));
                var relPath = FileUtils.GetRealRelativePath(fullPath, FilePaths.ModsDirectory);
                var updatedOn = File.Exists(fullPath) ? File.GetLastWriteTimeUtc(fullPath) : DateTime.MinValue;
                var key = new CacheKey(DataAddendumCacheType, $"{index++}:{modDef.Name}:{addendum.Name}");
                list.Add((key, FileVersionTuple.FromFile(relPath, updatedOn), addendum));
            }
        }
        return list;
    }

    internal IEnumerable<ProgressReport> BuildCache()
    {
        var sliderText = "Building MDDB Cache";
        yield return new ProgressReport(0, sliderText, "", true);

        var rebuildIndex = false;
        var reindexResources = new List<CacheKey>();
        var reindexSet = new HashSet<CacheKey>();

        void EnqueueReindex(CacheKey key)
        {
            if (reindexSet.Add(key))
            {
                reindexResources.Add(key);
            }
        }

        // Check CustomTag and CustomTagSet entries against CachedItems
        var customTagType = InternalCustomResourceType.CustomTag.ToString();
        var customTagSetType = InternalCustomResourceType.CustomTagSet.ToString();
        var allCustomTags = BetterBTRL.Instance.AllEntriesOfType(customTagType).OrderBy(x => x.Id).ToArray();
        var allCustomTagSets = BetterBTRL.Instance.AllEntriesOfType(customTagSetType).OrderBy(x => x.Id).ToArray();
        var dirtyCustomTags = new List<VersionManifestEntry>();
        var dirtyCustomTagSets = new List<VersionManifestEntry>();

        foreach (var tagEntry in allCustomTags)
        {
            var key = new CacheKey(tagEntry);
            if (CachedItems.TryGetValue(key, out var cached))
            {
                cached.CacheHit = true;
                if (!cached.Contains(tagEntry))
                {
                    CachedItems.Remove(key);
                    dirtyCustomTags.Add(tagEntry);
                }
            }
            else if (!tagEntry.IsVanillaOrDlc())
            {
                dirtyCustomTags.Add(tagEntry);
            }
        }

        foreach (var tagSetEntry in allCustomTagSets)
        {
            var key = new CacheKey(tagSetEntry);
            if (CachedItems.TryGetValue(key, out var cached))
            {
                cached.CacheHit = true;
                if (!cached.Contains(tagSetEntry))
                {
                    CachedItems.Remove(key);
                    dirtyCustomTagSets.Add(tagSetEntry);
                }
            }
            else if (!tagSetEntry.IsVanillaOrDlc())
            {
                dirtyCustomTagSets.Add(tagSetEntry);
            }
        }

        // Check DataAddendum entries against CachedItems: an addendum edit/addition/reorder on a warm cache requires a full rebuild
        var currentAddendums = GatherCurrentDataAddendums();
        var addendumsDirty = false;
        var hadPriorCache = CachedItems.Count > 0;
        foreach (var (key, tuple, _) in currentAddendums)
        {
            if (CachedItems.TryGetValue(key, out var cached))
            {
                cached.CacheHit = true;
                if (cached.UpdatedOn == FailedAddendumTime)
                {
                    // retry without a rebuild, which would otherwise happen on every start
                    addendumsDirty = true;
                }
                else if (!cached.Equals(tuple))
                {
                    addendumsDirty = true;
                    rebuildIndex = true;
                }
            }
            else
            {
                addendumsDirty = true;
                if (hadPriorCache)
                {
                    rebuildIndex = true;
                }
            }
        }

        // find entries missing in cache
        foreach (var type in BTConstants.MDDBTypes.OrderBy(x => x))
        {
            foreach (var manifestEntry in BetterBTRL.Instance.AllEntriesOfType(type).OrderBy(x => x.Id))
            {
                if (IsIgnored(manifestEntry, out var key))
                {
                    continue;
                }

                // see if it is already cached
                if (CachedItems.TryGetValue(key, out var cachedEntry))
                {
                    cachedEntry.CacheHit = true;

                    if (!cachedEntry.Contains(manifestEntry))
                    {
                        Log.Main.Info?.Log($"MDDBCache: {key} outdated in cache.");
                        CachedItems.Remove(key);
                        EnqueueReindex(key);
                    }
                }
                else if (!manifestEntry.IsVanillaOrDlc())
                {
                    Log.Main.Info?.Log($"MDDBCache: {key} missing in cache.");
                    EnqueueReindex(key);
                }
            }
        }

        // find entries that shouldn't be in cache (anymore)
        foreach (var kv in CachedItems)
        {
            if (!kv.Value.CacheHit)
            {
                Log.Main.Info?.Log($"MDDBCache: {kv.Key} left over in cache.");
                rebuildIndex = true;
            }
        }

        if (rebuildIndex)
        {
            Log.Main.Info?.Log("MDDBCache: Rebuilding.");
            Reset();
            SetHasChangedAndRemoveIndex();
            reindexResources.Clear();
            reindexSet.Clear();
            dirtyCustomTags.Clear();
            dirtyCustomTags.AddRange(allCustomTags.Where(e => !e.IsVanillaOrDlc()));
            dirtyCustomTagSets.Clear();
            dirtyCustomTagSets.AddRange(allCustomTagSets.Where(e => !e.IsVanillaOrDlc()));
            addendumsDirty = currentAddendums.Count > 0;

            foreach (var type in BTConstants.MDDBTypes.OrderBy(x => x))
            {
                foreach (var entry in BetterBTRL.Instance.AllEntriesOfType(type).OrderBy(x => x.Id))
                {
                    if (!IsIgnored(entry, out var key) && !entry.IsVanillaOrDlc())
                    {
                        EnqueueReindex(key);
                    }
                }
            }
        }

        // Prefetch JSON files in parallel across worker threads when many resources need indexing (cold warmup).
        var entriesToIndex = new List<(CacheKey Key, VersionManifestEntry Entry)>(reindexResources.Count);
        foreach (var key in reindexResources)
        {
            entriesToIndex.Add((key, BetterBTRL.Instance.EntryByIDAndType(key.Id, key.Type)));
        }

        var prefetchedTexts = new ConcurrentDictionary<CacheKey, string>();
        if (entriesToIndex.Count > 0)
        {
            yield return new ProgressReport(0, sliderText, $"Reading {entriesToIndex.Count} definition(s)", true);
            Parallel.ForEach(
                entriesToIndex,
                item =>
                {
                    if (!string.IsNullOrEmpty(item.Entry.AssetBundleName))
                    {
                        return;
                    }
                    try
                    {
                        _ = item.Entry.GetUpdatedOnForTracking();
                        prefetchedTexts[item.Key] = File.ReadAllText(item.Entry.FilePath);
                    }
                    catch (Exception)
                    {
                        // ModsManifest.GetText tries again below and logs the error
                    }
                }
            );
        }

        var hasDbWork = dirtyCustomTags.Count > 0 || dirtyCustomTagSets.Count > 0 || addendumsDirty || entriesToIndex.Count > 0;
        var inBatchTransaction = false;
        var commitFailed = false;
        if (hasDbWork)
        {
            try
            {
                MetadataDatabase.Instance.Execute("BEGIN TRANSACTION");
                inBatchTransaction = true;
            }
            catch (Exception e)
            {
                Log.Main.Warning?.Log("MDDBCache: Couldn't begin a batch transaction, indexing without one", e);
            }
        }

        try
        {
            if (dirtyCustomTags.Count > 0 || dirtyCustomTagSets.Count > 0)
            {
                CustomTagFeature.ProcessTags(dirtyCustomTags, dirtyCustomTagSets);
                SetHasChangedAndRemoveIndex();
                foreach (var tagEntry in dirtyCustomTags)
                {
                    CachedItems[new CacheKey(tagEntry)] = FileVersionTuple.From(tagEntry);
                }
                foreach (var tagSetEntry in dirtyCustomTagSets)
                {
                    CachedItems[new CacheKey(tagSetEntry)] = FileVersionTuple.From(tagSetEntry);
                }
            }

            if (addendumsDirty)
            {
                var failed = AddendumUtils.ProcessDataAddendums();
                SetHasChangedAndRemoveIndex();
                foreach (var (key, tuple, entry) in currentAddendums)
                {
                    CachedItems[key] = failed.Contains(entry) ? FileVersionTuple.FromFile(tuple.Path, FailedAddendumTime) : tuple;
                }
            }
            else if (currentAddendums.Count > 0)
            {
                AddendumUtils.RefreshCachedEnumerations();
            }

            var countCurrent = 0;
            var countMax = (float)entriesToIndex.Count;
            foreach (var (key, entry) in entriesToIndex)
            {
                yield return new ProgressReport(countCurrent++ / countMax, sliderText, $"{key.Type}\n{key.Id}");
                var hasPrefetched = prefetchedTexts.TryGetValue(key, out var prefetched);
                CacheUpdateCore(entry, prefetched, hasPrefetched);
            }
        }
        finally
        {
            if (inBatchTransaction)
            {
                try
                {
                    MetadataDatabase.Instance.Execute("COMMIT");
                }
                catch (Exception e)
                {
                    commitFailed = true;
                    Log.Main.Error?.Log("MDDBCache: Failed committing batch transaction, not saving so that the next start tries again", e);
                }
            }
        }

        if (commitFailed)
        {
            yield break;
        }

        yield return new ProgressReport(1, sliderText, "Saving cache index", true);
        Save();
    }
}
