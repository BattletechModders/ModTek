using System;
using System.IO;
using System.Text.RegularExpressions;
using HBS.Util;
using Newtonsoft.Json.Linq;

namespace ModTek.Util;

internal static class HBSJsonUtils
{
    internal static JObject ParseGameJSONFile(string path, bool log = false)
    {
        var content = File.ReadAllText(path);
        return ParseGameJSON(content, log);
    }

    internal static JObject ParseGameJSON(string content, bool log = false)
    {
        if (log)
        {
            Log.Main.Info?.Log("content: " + content);
        }

        try
        {
            return JObject.Parse(content);
        }
        catch (Exception)
        {
            // ignored
        }

        var commentsStripped = JSONSerializationUtility.StripHBSCommentsFromJSON(content);
        if (log)
        {
            Log.Main.Info?.Log("commentsStripped: " + commentsStripped);
        }

        var commasAdded = FixHBSJsonCommas(commentsStripped);
        if (log)
        {
            Log.Main.Info?.Log("commasAdded: " + commasAdded);
        }

        return JObject.Parse(commasAdded);
    }

    private static readonly Regex s_fixMissingCommasInJson = new(
        """(\]|\}|"|[A-Za-z0-9])\s*\n\s*(\[|\{|")""",
        RegexOptions.Singleline | RegexOptions.Compiled
    );
    private static string FixHBSJsonCommas(string json)
    {
        // add missing commas, this only fixes if there is a newline
        return s_fixMissingCommasInJson.Replace(json, "$1,\n$2");
    }
}