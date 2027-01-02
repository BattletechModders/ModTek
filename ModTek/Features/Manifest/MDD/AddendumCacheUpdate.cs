using System.Collections.Generic;

namespace ModTek.Features.Manifest.MDD;

internal sealed class AddendumCacheUpdate
{
    internal List<DataAddendumFile> Addendums { get; } = [];
    internal bool NeedsRebuild { get; set; }
    internal bool HasWork { get; set; }

    internal List<DataAddendumCacheEntry> BuildCache(HashSet<DataAddendumFile> failed)
    {
        var cache = new List<DataAddendumCacheEntry>();
        for (var index = 0; index < Addendums.Count; index++)
        {
            var addendum = Addendums[index];
            if (!failed.Contains(addendum))
            {
                cache.Add(new DataAddendumCacheEntry(index, addendum));
            }
        }
        return cache;
    }
}
