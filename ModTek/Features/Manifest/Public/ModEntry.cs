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

// TODO probably exposing too much as public, go through usages in RT
public class ModEntry
{
    private string _path;
    private ModDefEx _modDef;
    private string _cachedAbsolutePath;
    private string _cachedRelativePathToMods;

    [JsonProperty(Required = Required.Always)]
    public string Path
    {
        get => _path;
        set
        {
            _path = value;
            _cachedAbsolutePath = null;
            _cachedRelativePathToMods = null;
        }
    }

    // directory based methods, used during normalization
    public bool IsDirectory => Directory.Exists(AbsolutePath);

    // file based methods
    public bool IsFile => File.Exists(AbsolutePath);
    private DateTime UpdatedOn = VersionManifestEntryExtensions.UpdatedOnLazyTracking;
    internal DateTime GetUpdatedOnForTracking()
    {
        if (UpdatedOn == VersionManifestEntryExtensions.UpdatedOnLazyTracking)
        {
            UpdatedOn = File.GetLastWriteTimeUtc(AbsolutePath);
        }
        return UpdatedOn;
    }

    // the write time stays lazy: a directory listing can return an old one for hard-linked files (Vortex deployments)
    internal void SetKnownFile(string fullPath, string relativeToModDir)
    {
        _path = relativeToModDir;
        _cachedAbsolutePath = fullPath;
        _cachedRelativePathToMods = null;
        customResourceEntry = null;
    }

    public string FileNameWithoutExtension => System.IO.Path.GetFileNameWithoutExtension(Path);
    internal string RelativePathToMods => _cachedRelativePathToMods ??= FileUtils.GetRealRelativePath(AbsolutePath, FilePaths.ModsDirectory);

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
    public ModDefEx ModDef
    {
        get => _modDef;
        set
        {
            if (!ReferenceEquals(_modDef, value))
            {
                _modDef = value;
                _cachedAbsolutePath = null;
                _cachedRelativePathToMods = null;
            }
        }
    }

    [JsonIgnore]
    public string AbsolutePath => _cachedAbsolutePath ??= ModDef.GetFullPath(Path);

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
    private VersionManifestEntry customResourceEntry;
    internal VersionManifestEntry CreateVersionManifestEntry()
    {
        return customResourceEntry ??= new VersionManifestEntry(
            Id,
            AbsolutePath,
            Type,
            UpdatedOn,
            "1",
            AssetBundleName,
            AssetBundlePersistent
        );
    }
}
