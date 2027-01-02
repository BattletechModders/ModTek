using System.Linq;
using BattleTech.Data;
using HBS.Collections;
using ModTek.Features.CustomResources;
using Newtonsoft.Json;

namespace ModTek.Features.CustomTags;

internal static class CustomTagFeature
{
    internal static void ApplyMissingIndexes()
    {
        // fix for missing NOCASE index
        MetadataDatabase.Instance.Execute(
            "CREATE INDEX IF NOT EXISTS ModTek_TagSetTag_TagSetID_NoCase ON TagSetTag (TagSetID COLLATE NOCASE)"
        );
    }

    internal static void ProcessEntry(InternalCustomResourceType type, string json)
    {
        switch (type)
        {
            case InternalCustomResourceType.CustomTag:
                AddOrUpdateTag(json);
                break;
            case InternalCustomResourceType.CustomTagSet:
                AddOrUpdateTagSet(json);
                break;
        }
    }

    private static void AddOrUpdateTag(string fileContents)
    {
        var customTag = JsonConvert.DeserializeObject<CustomTag>(fileContents);

        var customTagMDD = customTag.ToTagMDD();
        MetadataDatabase.Instance.AddOrUpdate(customTagMDD);
    }

    private static void AddOrUpdateTagSet(string fileContents)
    {
        var customTagSet = JsonConvert.DeserializeObject<CustomTagSet>(fileContents);

        var tagSet_MDD = MetadataDatabase.Instance.Query<TagSet_MDD>(
                "SELECT * FROM TagSet WHERE TagSetID = @TagSetID",
                new { TagSetID = customTagSet.ID }
            )
            .FirstOrDefault();

        // TODO: Can error out, test for that
        var tagSetType = (TagSetType)customTagSet.TypeID;

        var tagSet = new TagSet(customTagSet.Tags);
        if (tagSet_MDD == null)
        {
            // Insert
            Log.Main.Info?.Log($"Creating new tagset: {customTagSet.ID} with tags: {string.Join(",", customTagSet.Tags)}");

            // TODO: If tagset is empty, use the other method
            MetadataDatabase.Instance.GetOrCreateTagSet(customTagSet.ID, tagSet, tagSetType);
        }
        else
        {
            // Update
            Log.Main.Info?.Log($"Updating tagset: {customTagSet.ID} to type: {(TagSetType)customTagSet.TypeID} and tags: {string.Join(",", customTagSet.Tags)}");
            MetadataDatabase.Instance.UpdateTagSet(customTagSet.ID, tagSet);
        }
    }
}
