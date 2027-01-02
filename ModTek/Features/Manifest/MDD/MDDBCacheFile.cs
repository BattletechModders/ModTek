using System.Collections.Generic;
using Newtonsoft.Json;

namespace ModTek.Features.Manifest.MDD;

internal class MDDBCacheFile
{
    // v2: before this, resources that failed to index were cached as if they had been indexed
    // v3: CustomTag, CustomTagSet and DataAddendum files are tracked too
    internal const int CurrentVersion = 3;

    [JsonProperty(Required = Required.Always)]
    internal int Version = CurrentVersion;

    [JsonProperty(Required = Required.Always)]
    internal List<KeyValuePair<CacheKey, FileVersionTuple>> Items = [];

    [JsonProperty(Required = Required.Always)]
    internal List<DataAddendumCacheEntry> Addendums = [];
}
