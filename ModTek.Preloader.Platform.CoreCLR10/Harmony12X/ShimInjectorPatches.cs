using System;
using System.Reflection;
using System.Runtime.Loader;
using HarmonyLib;

namespace ModTek.Preloader.Harmony12X;

internal static class CoreClrShimPatches
{
    internal static void Register(DynamicShimInjector shimInjector)
    {
        // on CoreCLR the getters that actually run are RuntimeAssembly's overrides
        var runtimeAssembly = Type.GetType("System.Reflection.RuntimeAssembly");
        ShimInjectorPatches.Register(
            shimInjector,
            runtimeAssembly?.GetProperty("Location", BindingFlags.Public | BindingFlags.Instance)?.GetGetMethod(),
            runtimeAssembly?.GetProperty("CodeBase", BindingFlags.Public | BindingFlags.Instance)?.GetGetMethod(),
            typeof(AssemblyLoadPatches)
        );
    }

    // nesting avoids this being loaded by Utilities.BuildExtensionMethodCacheForType
    private static class AssemblyLoadPatches
    {
        [HarmonyPatch(typeof(Assembly), nameof(Assembly.LoadFrom), typeof(string))]
        [HarmonyPrefix]
        private static void LoadFrom_Prefix(ref string assemblyFile)
        {
            ShimInjectorPatches.InjectPath(ref assemblyFile);
        }

        [HarmonyPatch(typeof(Assembly), nameof(Assembly.LoadFile), typeof(string))]
        [HarmonyPrefix]
        private static void LoadFile_Prefix(ref string path)
        {
            ShimInjectorPatches.InjectPath(ref path);
        }

        [HarmonyPatch(typeof(AssemblyLoadContext), nameof(AssemblyLoadContext.LoadFromAssemblyPath))]
        [HarmonyPrefix]
        private static void LoadFromAssemblyPath_Prefix(ref string assemblyPath)
        {
            ShimInjectorPatches.InjectPath(ref assemblyPath);
        }

        [HarmonyPatch(typeof(Assembly), nameof(Assembly.Load), typeof(byte[]))]
        [HarmonyPrefix]
        private static void LoadBytes_Prefix(ref byte[] rawAssembly)
        {
            ShimInjectorPatches.InjectBytes(ref rawAssembly);
        }

        [HarmonyPatch(typeof(Assembly), nameof(Assembly.Load), typeof(byte[]), typeof(byte[]))]
        [HarmonyPrefix]
        private static void LoadBytesWithSymbols_Prefix(ref byte[] rawAssembly)
        {
            ShimInjectorPatches.InjectBytes(ref rawAssembly);
        }
    }
}
