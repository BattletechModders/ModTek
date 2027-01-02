using System.Collections.Generic;
using BattleTech;

namespace ModTek.Features.Manifest.MDD;

internal sealed class MDDBCachePlan
{
    internal bool NeedsRebuild;
    internal List<(CacheKey Key, VersionManifestEntry Entry)> EntriesToIndex = [];
    internal HashSet<CacheKey> KeysToRemove = [];
}
