using System;
using Newtonsoft.Json;

namespace ModTek.Features.Manifest.MDD;

internal class DataAddendumCacheEntry : IEquatable<DataAddendumCacheEntry>
{
    [JsonProperty(Required = Required.Always)]
    internal string ModName;

    [JsonProperty(Required = Required.Always)]
    internal string Name;

    [JsonProperty(Required = Required.Always)]
    internal int Index;

    [JsonProperty(Required = Required.Always)]
    internal FileVersionTuple Version;

    internal DataAddendumCacheEntry()
    {
    }

    internal DataAddendumCacheEntry(int index, DataAddendumFile file)
    {
        ModName = file.ModName;
        Name = file.Name;
        Index = index;
        Version = file.Version;
    }

    public bool Equals(DataAddendumCacheEntry other)
    {
        if (ReferenceEquals(null, other))
        {
            return false;
        }
        if (ReferenceEquals(this, other))
        {
            return true;
        }
        return ModName == other.ModName
            && Name == other.Name
            && Index == other.Index
            && Version.Equals(other.Version);
    }

    public override bool Equals(object obj)
    {
        return Equals(obj as DataAddendumCacheEntry);
    }

    public override int GetHashCode()
    {
        unchecked
        {
            var hashCode = ModName != null ? ModName.GetHashCode() : 0;
            hashCode = (hashCode * 397) ^ (Name != null ? Name.GetHashCode() : 0);
            hashCode = (hashCode * 397) ^ Index;
            hashCode = (hashCode * 397) ^ Version.GetHashCode();
            return hashCode;
        }
    }
}
