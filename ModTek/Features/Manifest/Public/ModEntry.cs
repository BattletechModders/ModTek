using System;
using System.ComponentModel;
using System.IO;
using BattleTech;
using ModTek.Common.Utils;
using ModTek.Features.CustomResources;
using ModTek.Features.Manifest.MDD;
using ModTek.Misc;
using Newtonsoft.Json;

// ReSharper disable once CheckNamespace
namespace ModTek;

internal class ModEntry
{
    [JsonProperty(Required = Required.Always)]
    public string Path { get; set; }

    // directory based methods, used during normalization
    public bool IsDirectory => Directory.Exists(AbsolutePath);

    // file based methods
    public bool IsFile => File.Exists(AbsolutePath);
    private DateTime UpdatedOn = VersionManifestEntryExtensions.UpdatedOnLazyTracking;

    // get write time lazy: a directory listing can return an old one for hard-linked files (Vortex deployments)
    internal DateTime GetUpdatedOnForTracking()
    {
        if (UpdatedOn == VersionManifestEntryExtensions.UpdatedOnLazyTracking)
        {
            UpdatedOn = File.GetLastWriteTimeUtc(AbsolutePath);
        }
        return UpdatedOn;
    }

    internal void Initialize(string absolutePath)
    {
        AbsolutePath = absolutePath;
        RelativePathToMods = null;
        ManifestEntry = null;
    }

    public string FileNameWithoutExtension => System.IO.Path.GetFileNameWithoutExtension(Path);

    internal string RelativePathToMods
    {
        // lazy since its not used everywhere, saves performance
        get => field ??= FileUtils.GetRealRelativePathFromFullPaths(AbsolutePath, FilePaths.ModsDirectory);
        private set;
    }

    internal bool IsJson => FileUtils.IsJson(Path);
    internal bool IsTxt => FileUtils.IsTxt(Path);
    internal bool IsCsv => FileUtils.IsCsv(Path);

    public string Type { get; set; }
    internal bool IsTypeCustomResource => CustomResourcesFeature.IsCustomResourceType(Type);

    public string Id { get; set; }

    public string AddToAddendum { get; set; }
    public string RequiredContentPack { get; set; }
    public string AssetBundleName { get; set; }
    public bool? AssetBundlePersistent { get; set; }

    [DefaultValue(false)]
    public bool ShouldMergeJSON { get; set; }

    [DefaultValue(false)]
    public bool ShouldAppendText { get; set; }

    [DefaultValue(true)]
    public bool AddToDB { get; set; } = true;

    public ModEntry copy()
    {
        return (ModEntry)MemberwiseClone();
    }

    [JsonIgnore]
    public string AbsolutePath { get; private set; }

    public override string ToString()
    {
        var extra = Type;

        if (AddToAddendum != null)
        {
            extra += " " + nameof(AddToAddendum) + "=" + AddToAddendum;
        }
        if (AssetBundleName != null)
        {
            extra += " " + nameof(AssetBundleName) + "=" + AssetBundleName;
        }
        if (RequiredContentPack != null)
        {
            extra += " " + nameof(RequiredContentPack) + "=" + RequiredContentPack;
        }

        return $"{Id} ({extra}): {RelativePathToMods}";
    }

    public string ToShortString()
    {
        return $"{Id} ({Type})";
    }

    [JsonIgnore]
    internal VersionManifestEntry ManifestEntry
    {
        get => field ??= new VersionManifestEntry(
            Id,
            AbsolutePath,
            Type,
            UpdatedOn,
            "1",
            AssetBundleName,
            AssetBundlePersistent
        );
        private set;
    }
}
