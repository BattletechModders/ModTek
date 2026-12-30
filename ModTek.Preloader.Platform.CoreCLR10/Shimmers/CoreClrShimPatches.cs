using System;
using System.Reflection;
using System.Runtime.Loader;
using HarmonyLib;
using ModTek.Preloader.AssemblyResolution;

namespace ModTek.Preloader.Shimmers;

internal static class CoreClrShimPatches
{
    private static ShimInjector _injector;

    internal static void Register(AssemblyResolver resolver)
    {
        _injector = new ShimInjector(resolver);
        var harmony = new HarmonyLib.Harmony("ModTek.Preloader.Shimmers");
        harmony.PatchAll(typeof(AssemblyLoadPatches));

        // on CoreCLR the getters that actually run are RuntimeAssembly's overrides
        var runtimeAssembly = typeof(Assembly).Assembly.GetType("System.Reflection.RuntimeAssembly")!;
        harmony.Patch(
            runtimeAssembly.GetProperty(nameof(Assembly.Location), BindingFlags.Public | BindingFlags.Instance)!.GetGetMethod()!,
            prefix: new HarmonyMethod(typeof(ShimmedAssemblyLocationPatches), nameof(ShimmedAssemblyLocationPatches.LocationPrefix))
        );
        harmony.Patch(
            runtimeAssembly.GetProperty(nameof(Assembly.CodeBase), BindingFlags.Public | BindingFlags.Instance)!.GetGetMethod()!,
            prefix: new HarmonyMethod(typeof(ShimmedAssemblyLocationPatches), nameof(ShimmedAssemblyLocationPatches.CodeBasePrefix))
        );
    }

    // nesting avoids this being loaded by Utilities.BuildExtensionMethodCacheForType
    private static class AssemblyLoadPatches
    {
        [HarmonyPatch(typeof(Assembly), nameof(Assembly.LoadFrom), typeof(string))]
        [HarmonyPrefix]
        private static void LoadFrom_Prefix(ref string assemblyFile)
        {
            _injector.InjectPath(ref assemblyFile);
        }

        [HarmonyPatch(typeof(Assembly), nameof(Assembly.LoadFile), typeof(string))]
        [HarmonyPrefix]
        private static void LoadFile_Prefix(ref string path)
        {
            _injector.InjectPath(ref path);
        }

        [HarmonyPatch(typeof(AssemblyLoadContext), nameof(AssemblyLoadContext.LoadFromAssemblyPath))]
        [HarmonyPrefix]
        private static void LoadFromAssemblyPath_Prefix(ref string assemblyPath)
        {
            _injector.InjectPath(ref assemblyPath);
        }

        [HarmonyPatch(typeof(Assembly), nameof(Assembly.Load), typeof(byte[]))]
        [HarmonyPrefix]
        private static void LoadBytes_Prefix(ref byte[] rawAssembly)
        {
            _injector.InjectBytes(ref rawAssembly);
        }

        [HarmonyPatch(typeof(Assembly), nameof(Assembly.Load), typeof(byte[]), typeof(byte[]))]
        [HarmonyPrefix]
        private static void LoadBytesWithSymbols_Prefix(ref byte[] rawAssembly)
        {
            _injector.InjectBytes(ref rawAssembly);
        }
    }
}
