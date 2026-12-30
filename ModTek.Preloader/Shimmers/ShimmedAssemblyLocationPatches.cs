using System;
using System.Reflection;
using ModTek.Common.Utils;

namespace ModTek.Preloader.Shimmers;

internal static class ShimmedAssemblyLocationPatches
{
    internal static bool LocationPrefix(Assembly __instance, ref string __result)
    {
        if (__instance.TryGetOriginalLocation(out var path))
        {
            __result = path;
            return false;
        }
        return true;
    }

    internal static bool CodeBasePrefix(Assembly __instance, ref string __result)
    {
        if (__instance.TryGetOriginalLocation(out var path))
        {
            __result = new Uri(path).AbsoluteUri;
            return false;
        }
        return true;
    }
}
