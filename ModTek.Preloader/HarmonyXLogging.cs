using ModTek.Common.Globals;
using ModTek.Common.Logging;
using ModTek.Preloader.Loader;

namespace ModTek.Preloader;

internal static class HarmonyXLogging
{
    internal static void Setup()
    {
        var filter = Config.Instance.HarmonyXLogChannelFilter;
        if (filter > 0)
        {
            HarmonyLib.Tools.Logger.ChannelFilter = (HarmonyLib.Tools.Logger.LogChannel)filter;
            var logger = new SimpleLogger(Paths.HarmonyLogFile);
            HarmonyLib.Tools.Logger.MessageReceived += (_, args) =>
            {
                logger.Log($"[{args.LogChannel}] {args.Message}");
            };
        }
        Logger.Main.Log($"HarmonyX channel filter(s): {HarmonyLib.Tools.Logger.ChannelFilter}");
    }
}
