using HarmonyLib;
using HBS.Logging;

namespace ModTemplate;

public static class Main
{
    private static readonly ILog s_log = Logger.GetLogger(nameof(ModTemplate));
    public static void Start()
    {
        // apply all patches that are in classes annotated with [HarmonyPatch]
        Harmony.CreateAndPatchAll(typeof(Main).Assembly);

        // run a specific patch found in a class which wasn't annotated with HarmonyPatch and therefore wasn't applied earlier
        Harmony.CreateAndPatchAll(typeof(Main));

        s_log.Log("Started");
    }

    [HarmonyPatch(typeof(VersionInfo), nameof(VersionInfo.GetReleaseVersion))]
    [HarmonyPostfix]
    [HarmonyAfter("io.github.mpstark.ModTek")]
    static void GetReleaseVersion(ref string __result)
    {
        var old = __result;
#if NET472
        __result = old + "\nMy Mod Template shows up on Unity 2018!";
#else
        __result = old + "\nMy Mod Template shows up on Unity 7!";
#endif
    }
}
