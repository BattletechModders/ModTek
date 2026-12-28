using System;
using System.Diagnostics;
using System.Reflection;
using System.Threading;

namespace ModTek.Features.Logging.Patches;

[HarmonyPatch]
internal static class Thread_StartInternal_Patch
{
    public static bool Prepare()
    {
        return ModTek.Enabled && ModTek.Config.Logging.LogThreadStarts;
    }

    public static MethodBase TargetMethod()
    {
        // for now, make sure to hook into managed and not pinvoke methods to avoid 2GB patching issue
        return AccessTools.DeclaredMethod(typeof(Thread), "StartCore") // CoreCLR .NET 10
            ?? AccessTools.DeclaredMethod(typeof(Thread), "StartInternal"); // Mono .NET 4.7.2
    }

    // Log before the thread starts:
    // - inform before a thread start would fail
    // - avoids issues where behavior requires a thread start to immediately return once the thread started
    public static void Prefix(Thread __instance)
    {
        Log.Debugger.Debug?.Log("A thread is starting with ThreadId=" + __instance.ManagedThreadId + Environment.NewLine + new StackTrace(4));
    }
}