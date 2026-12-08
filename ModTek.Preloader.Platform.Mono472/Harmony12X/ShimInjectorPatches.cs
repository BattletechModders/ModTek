using System;
using System.Reflection;
using HarmonyLib;
using ModTek.Preloader.Loader;

namespace ModTek.Preloader.Harmony12X;

internal sealed class ShimInjectorPatches : ShimInjectorPatchesBase
{
    protected override void RegisterLoadPatches(HarmonyLib.Harmony harmony)
    {
        harmony.PatchAll(typeof(AssemblyLoadFromPatch));
        harmony.PatchAll(typeof(AssemblyLoadPatches));
    }

    protected override MethodBase GetLocationGetter()
    {
        return typeof(Assembly).GetProperty(nameof(Assembly.Location), BindingFlags.Public | BindingFlags.Instance)?.GetGetMethod();
    }

    protected override MethodBase GetCodeBaseGetter()
    {
        return typeof(Assembly).GetProperty(nameof(Assembly.CodeBase), BindingFlags.Public | BindingFlags.Instance)?.GetGetMethod();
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
            InjectPath(ref __0);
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
            InjectBytes(ref rawAssembly);
        }
    }
}
