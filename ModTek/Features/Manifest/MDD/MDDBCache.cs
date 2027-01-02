using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using BattleTech.Data;
using ModTek.Common.Utils;
using ModTek.Features.CustomTags;
using ModTek.Misc;
using ModTek.UI;
using CacheDB = System.Collections.Generic.Dictionary<ModTek.Features.Manifest.CacheKey, ModTek.Features.Manifest.FileVersionTuple>;

namespace ModTek.Features.Manifest.MDD;

internal class MDDBCache
{
    private static string PersistentDirPath => FilePaths.MDDBCacheDirectory;
    private readonly string PersistentFilePath;

    private static string MDDBPath => FilePaths.MDDBPath;
    private static string ModMDDBPath => FilePaths.ModMDDBPath;

    private CacheDB CachedItems { get; }
    private List<DataAddendumCacheEntry> CachedAddendums { get; set; }
    private readonly MDDBCacheIndexer indexer = new();

    private bool hasChanges;
    private void MarkCacheDirty()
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
                    CachedAddendums = cacheFile.Addendums;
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
        CachedAddendums = [];
        Reset();
    }

    private void Reset()
    {
        FileUtils.CleanDirectory(PersistentDirPath);

        File.Copy(MDDBPath, ModMDDBPath);

        // create a new one if it doesn't exist or couldn't be added
        Log.Main.Info?.Log("MDDBCache: Copying over DB and rebuilding cache.");
        CachedItems.Clear();
        CachedAddendums.Clear();
        MetadataDatabase.ReloadFromDisk();
        CustomTagFeature.ApplyMissingIndexes();
    }

    private readonly Stopwatch saveSW = new();
    private void Save()
    {
        try
        {
            saveSW.Restart();
            if (!hasChanges)
            {
                Log.Main.Info?.Log("MDDBCache: No changes detected, skipping save.");
                return;
            }

            MetadataDatabase.SaveMDDToPath();
            Log.Main.Info?.Log("MDDBCache: Saved MDD.");

            if (hasChanges)
            {
                ModTekCacheStorage.WriteTo(new MDDBCacheFile
                {
                    Items = CachedItems.ToList(),
                    Addendums = CachedAddendums.ToList()
                }, PersistentFilePath);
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

    internal void AddToNotIndexable(ModEntry entry)
    {
        indexer.AddToNotIndexable(entry);
    }

    private void ApplyAddendums(AddendumCacheUpdate update)
    {
        if (!update.HasWork)
        {
            if (update.Addendums.Count > 0)
            {
                AddendumUtils.RefreshCachedEnumerations(update.Addendums);
            }
            return;
        }

        var (changed, failed) = AddendumUtils.ProcessDataAddendums(update.Addendums);
        var newCache = update.BuildCache(failed);
        if (changed || !CachedAddendums.SequenceEqual(newCache))
        {
            MarkCacheDirty();
        }
        CachedAddendums = newCache;
    }

    internal IEnumerable<ProgressReport> BuildCache()
    {
        var sliderText = "Building MDDB Cache";
        yield return new ProgressReport(0, sliderText, "", true);

        var addendumUpdate = AddendumCache.PrepareUpdate(CachedAddendums);
        var plan = MDDBCachePlanner.Plan(
            CachedItems,
            indexer.IsIgnored,
            addendumUpdate.NeedsRebuild
        );
        if (plan.NeedsRebuild)
        {
            Reset();
            MarkCacheDirty();
            addendumUpdate = AddendumCache.PrepareUpdate(CachedAddendums);
        }
        else
        {
            foreach (var key in plan.KeysToRemove)
            {
                CachedItems.Remove(key);
            }
        }

        var prefetchedTexts = Array.Empty<string>();
        if (plan.EntriesToIndex.Count > 0)
        {
            yield return new ProgressReport(0, sliderText, $"Reading {plan.EntriesToIndex.Count} definition(s)", true);
            prefetchedTexts = MDDBCacheIndexer.PrefetchJson(plan.EntriesToIndex);
        }

        var hasDbWork = addendumUpdate.HasWork
            || plan.EntriesToIndex.Count > 0;
        var transactionOpen = false;
        var transactionCompleted = false;
        var commitFailed = false;
        if (hasDbWork)
        {
            try
            {
                MetadataDatabase.Instance.Execute("BEGIN TRANSACTION");
                transactionOpen = true;
            }
            catch (Exception e)
            {
                Log.Main.Warning?.Log("MDDBCache: Couldn't begin a batch transaction, indexing without one", e);
            }
        }

        try
        {
            ApplyAddendums(addendumUpdate);

            var countCurrent = 0;
            var countMax = (float)plan.EntriesToIndex.Count;
            for (var index = 0; index < plan.EntriesToIndex.Count; index++)
            {
                var (key, entry) = plan.EntriesToIndex[index];
                yield return new ProgressReport(countCurrent++ / countMax, sliderText, $"{key.Type}\n{key.Id}");
                if (indexer.TryIndex(entry, prefetchedTexts[index], out var indexedKey))
                {
                    if (!entry.IsVanillaOrDlc())
                    {
                        MarkCacheDirty();
                        CachedItems[indexedKey] = FileVersionTuple.From(entry);
                    }
                }
                else if (CachedItems.Remove(indexedKey))
                {
                    MarkCacheDirty();
                }
            }
            transactionCompleted = true;
        }
        finally
        {
            if (transactionOpen)
            {
                if (transactionCompleted)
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
                else
                {
                    try
                    {
                        MetadataDatabase.Instance.Execute("ROLLBACK");
                    }
                    catch (Exception)
                    {
                        // SQLite already rolled back by itself on errors such as disk full
                    }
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
