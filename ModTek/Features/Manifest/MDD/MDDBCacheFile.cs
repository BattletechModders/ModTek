using System.Collections.Generic;
using Newtonsoft.Json;

namespace ModTek.Features.Manifest.MDD;

internal class MDDBCacheFile
{
    // v2: before this, resources that failed to index were cached as if they had been indexed
    internal const int CurrentVersion = 2;

    [JsonProperty(Required = Required.Always)]
    internal int Version = CurrentVersion;

    [JsonProperty(Required = Required.Always)]
    internal List<KeyValuePair<CacheKey, FileVersionTuple>> Items = [];
}
