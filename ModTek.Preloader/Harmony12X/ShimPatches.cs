using System;
using System.Reflection;
using HarmonyLib;
using ModTek.Common.Globals;
using ModTek.Common.Logging;
using ModTek.Common.Utils;
using ModTek.Preloader.AssemblyResolution;
using ModTek.Preloader.Loader;

namespace ModTek.Preloader.Harmony12X;

internal static class ShimPatches
{
    private static AssemblyResolver _resolver;

    internal static void Register(
        AssemblyResolver resolver,
        MethodBase locationGetter,
        MethodBase codeBaseGetter,
        params Type[] loadPatchTypes)
    {
        _resolver = resolver;

        {
            var filter = Config.Instance.Harmony12XLogChannelFilter;
            Logger.Main.Log($"HarmonyX channel filter(s): {HarmonyLib.Tools.Logger.ChannelFilter}");
            if (filter > 0)
            {
                HarmonyLib.Tools.Logger.ChannelFilter = (HarmonyLib.Tools.Logger.LogChannel)filter;
                var logger = new SimpleLogger(Paths.HarmonyLogFile);
                HarmonyLib.Tools.Logger.MessageReceived += (_, args) =>
                {
                    logger.Log($"[{args.LogChannel}] {args.Message}");
                };
            }
        }

        var harmony = new HarmonyLib.Harmony("ModTekPreloader.Harmony12X");
        foreach (var patchType in loadPatchTypes)
        {
            harmony.PatchAll(patchType);
        }

        if (Config.Instance.Harmony12XFakeAssemblyLocationEnabled)
        {
            if (locationGetter != null)
            {
                harmony.Patch(
                    locationGetter,
                    prefix: new HarmonyMethod(typeof(ShimPatches), nameof(OriginalLocation))
                );
            }
            if (codeBaseGetter != null)
            {
                harmony.Patch(
                    codeBaseGetter,
                    prefix: new HarmonyMethod(typeof(ShimPatches), nameof(OriginalCodeBase))
                );
            }
        }
    }

    internal static void InjectPath(ref string assemblyFile)
    {
        if (string.IsNullOrEmpty(assemblyFile) || _resolver == null)
        {
            return;
        }
        _resolver.InjectShimIfNecessary(ref assemblyFile);
    }

    internal static void InjectBytes(ref byte[] rawAssembly)
    {
        try
        {
            _resolver?.ShimmerService?.InjectShimIfNecessary(ref rawAssembly);
        }
        catch (Exception e)
        {
            Logger.Main.Log("Exception injecting shim: " + e);
        }
    }

    private static bool OriginalLocation(Assembly __instance, ref string __result)
    {
        if (__instance.TryGetOriginalLocation(out var path))
        {
            __result = path;
            return false;
        }
        return true;
    }

    private static bool OriginalCodeBase(Assembly __instance, ref string __result)
    {
        if (__instance.TryGetOriginalLocation(out var path))
        {
            __result = new Uri(path).AbsoluteUri;
            return false;
        }
        return true;
    }
}
