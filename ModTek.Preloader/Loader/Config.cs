using System;
using System.IO;
using System.Text.RegularExpressions;
using ModTek.Common.Globals;
using ModTek.Common.Utils;

namespace ModTek.Preloader.Loader;

internal class Config
{
    internal readonly string _Description = $"When changing any of the listed settings, copy the relevant parts into `{FileUtils.GetRelativePath(Paths.PreloaderConfigFile)}`. This is not a normal JSON format, each key-value pairs have to be on separate lines.";
    internal readonly string HarmonyXLogChannelFilter_Description
        = $"The channels to log into `{FileUtils.GetRelativePath(Paths.HarmonyLogFile)}`: None=0 Info=2 IL=4 Warn=8 Error=16 Debug=32 All=62";
    internal int HarmonyXLogChannelFilter = 26;

    internal static Config Instance = new();

    private Config()
    {
        FileUtils.CreateDirectoryForFile(Paths.PreloaderConfigDefaultsFile);
        File.WriteAllText(
            Paths.PreloaderConfigDefaultsFile,
            $$"""
              {
                "_Description": "{{_Description}}",
                "HarmonyXLogChannelFilter_Description": "{{HarmonyXLogChannelFilter_Description}}",
                "HarmonyXLogChannelFilter": {{HarmonyXLogChannelFilter}}
              }
              """
        );

        if (File.Exists(Paths.PreloaderConfigFile))
        {
            try
            {
                var text = File.ReadAllText(Paths.PreloaderConfigFile);
                // avoid preloading a JSON library, so let's do some Regex instead
                var regex = new Regex("""^\s*"([^"]+?)"\s*:\s*(.+?)\s*,?\s*$""", RegexOptions.Multiline);
                foreach (Match match in regex.Matches(text))
                {
                    var key = match.Groups[1].Value;
                    var value = match.Groups[2].Value;
                    switch (key)
                    {
                        case "HarmonyXLogChannelFilter":
                            HarmonyXLogChannelFilter = int.Parse(value);
                            break;
                    }
                }
            }
            catch (Exception e)
            {
                Logger.Main.Log($"Could not read config at {Paths.PreloaderConfigFile}: {e}");
            }
        }
        else
        {
            File.WriteAllText(Paths.PreloaderConfigFile, "{}");
        }
    }
}