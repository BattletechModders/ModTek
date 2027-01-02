using System.Collections.Generic;

namespace ModTek.Features.Manifest.MDD;

internal static class AddendumCache
{
    internal static AddendumCacheUpdate PrepareUpdate(IReadOnlyList<DataAddendumCacheEntry> cachedAddendums)
    {
        var update = new AddendumCacheUpdate();
        update.Addendums.AddRange(AddendumUtils.GatherCurrentAddendums());

        var cachedByKey = new Dictionary<(string ModName, string Name, int Index), DataAddendumCacheEntry>();
        foreach (var cached in cachedAddendums)
        {
            cachedByKey[(cached.ModName, cached.Name, cached.Index)] = cached;
        }

        var seenKeys = new HashSet<(string ModName, string Name, int Index)>();
        for (var index = 0; index < update.Addendums.Count; index++)
        {
            var addendum = update.Addendums[index];
            var key = (addendum.ModName, addendum.Name, index);
            if (cachedByKey.TryGetValue(key, out var cached))
            {
                seenKeys.Add(key);
                if (!cached.Version.Equals(addendum.Version))
                {
                    update.HasWork = true;
                    update.NeedsRebuild = true;
                }
            }
            else
            {
                // Missing entries are new or previously failed addendums; retry them without rebuilding.
                update.HasWork = true;
            }
        }

        foreach (var cached in cachedAddendums)
        {
            var key = (cached.ModName, cached.Name, cached.Index);
            if (!seenKeys.Contains(key))
            {
                update.HasWork = true;
                update.NeedsRebuild = true;
            }
        }

        return update;
    }
}
