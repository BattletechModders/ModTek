using System;
using System.Reflection;
using HarmonyLib;
using ModTek.Preloader.AssemblyResolution;

namespace ModTek.Preloader.Shimmers;

internal static class Mono472ShimPatches
{
    private static ShimInjector _injector;

    internal static void Register(AssemblyResolver resolver)
    {
        _injector = new ShimInjector(resolver);
        var harmony = new HarmonyLib.Harmony("ModTek.Preloader.Shimmers");
        harmony.PatchAll(typeof(AssemblyLoadFromPatch));
        harmony.PatchAll(typeof(AssemblyLoadFilePatch));
        harmony.PatchAll(typeof(AssemblyLoadPatches));

        harmony.Patch(
            typeof(Assembly).GetProperty(nameof(Assembly.Location), BindingFlags.Public | BindingFlags.Instance)!.GetGetMethod()!,
            prefix: new HarmonyMethod(typeof(ShimmedAssemblyLocationPatches), nameof(ShimmedAssemblyLocationPatches.LocationPrefix))
        );
        harmony.Patch(
            typeof(Assembly).GetProperty(nameof(Assembly.CodeBase), BindingFlags.Public | BindingFlags.Instance)!.GetGetMethod()!,
            prefix: new HarmonyMethod(typeof(ShimmedAssemblyLocationPatches), nameof(ShimmedAssemblyLocationPatches.CodeBasePrefix))
        );
    }

    // Unity 6 Mono's LoadFrom helper adds a StackCrawlMark& parameter, while retail 2018.4 uses (string, bool)
    private static class AssemblyLoadFromPatch
    {
        private static MethodBase TargetMethod()
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
            var stackCrawlMark = typeof(object).Assembly.GetType("System.Threading.StackCrawlMark")?.MakeByRefType();
            return (stackCrawlMark != null
                    ? typeof(Assembly).GetMethod(nameof(Assembly.LoadFrom), flags, null, new[] { typeof(string), typeof(bool), stackCrawlMark }, null)
                    : null)
                ?? typeof(Assembly).GetMethod(nameof(Assembly.LoadFrom), flags, null, new[] { typeof(string), typeof(bool) }, null)
                ?? typeof(Assembly).GetMethod(nameof(Assembly.LoadFrom), BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string) }, null);
        }

        [HarmonyPatch]
        [HarmonyPrefix]
        private static void LoadFrom_Prefix(ref string __0)
        {
            _injector.InjectPath(ref __0);
        }
    }

    private static class AssemblyLoadFilePatch
    {
        [HarmonyPatch(typeof(Assembly), nameof(Assembly.LoadFile), typeof(string))]
        [HarmonyPrefix]
        private static void LoadFile_Prefix(ref string path)
        {
            _injector.InjectPath(ref path);
        }
    }

    // nesting avoids this being loaded by Utilities.BuildExtensionMethodCacheForType
    private static class AssemblyLoadPatches
    {
        [HarmonyPatch(typeof(AppDomain), "LoadAssembly", MethodType.Normal)]
        [HarmonyPrefix]
        private static bool LoadAssembly_Prefix(ref string assemblyRef)
        {
            Logger.Main.Log("Warning: AppDomain.LoadAssembly called, which does not support shimming: " + assemblyRef);
            return true;
        }

        [HarmonyPatch(typeof(AppDomain), "LoadAssemblyRaw", MethodType.Normal)]
        [HarmonyPrefix]
        private static void LoadAssemblyRaw_Prefix(ref byte[] rawAssembly)
        {
            _injector.InjectBytes(ref rawAssembly);
        }
    }
}
