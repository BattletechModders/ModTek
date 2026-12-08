using System;
using System.Reflection;
using System.Runtime.Loader;
using HarmonyLib;

namespace ModTek.Preloader.Harmony12X;

internal sealed class ShimInjectorPatches : ShimInjectorPatchesBase
{
    protected override void RegisterLoadPatches(HarmonyLib.Harmony harmony)
    {
        harmony.PatchAll(typeof(AssemblyLoadPatches));
    }

    // on CoreCLR the getters that actually run are RuntimeAssembly's overrides
    protected override MethodBase GetLocationGetter()
    {
        var runtimeAssembly = Type.GetType("System.Reflection.RuntimeAssembly");
        return runtimeAssembly?.GetProperty("Location", BindingFlags.Public | BindingFlags.Instance)?.GetGetMethod();
    }

    protected override MethodBase GetCodeBaseGetter()
    {
        var runtimeAssembly = Type.GetType("System.Reflection.RuntimeAssembly");
        return runtimeAssembly?.GetProperty("CodeBase", BindingFlags.Public | BindingFlags.Instance)?.GetGetMethod();
    }

    // nesting avoids this being loaded by Utilities.BuildExtensionMethodCacheForType
    private static class AssemblyLoadPatches
    {
        [HarmonyPatch(typeof(Assembly), nameof(Assembly.LoadFrom), typeof(string))]
        [HarmonyPrefix]
        private static void LoadFrom_Prefix(ref string assemblyFile)
        {
            InjectPath(ref assemblyFile);
        }

        [HarmonyPatch(typeof(Assembly), nameof(Assembly.LoadFile), typeof(string))]
        [HarmonyPrefix]
        private static void LoadFile_Prefix(ref string path)
        {
            InjectPath(ref path);
        }

        [HarmonyPatch(typeof(AssemblyLoadContext), nameof(AssemblyLoadContext.LoadFromAssemblyPath))]
        [HarmonyPrefix]
        private static void LoadFromAssemblyPath_Prefix(ref string assemblyPath)
        {
            InjectPath(ref assemblyPath);
        }

        [HarmonyPatch(typeof(Assembly), nameof(Assembly.Load), typeof(byte[]))]
        [HarmonyPrefix]
        private static void LoadBytes_Prefix(ref byte[] rawAssembly)
        {
            InjectBytes(ref rawAssembly);
        }

        [HarmonyPatch(typeof(Assembly), nameof(Assembly.Load), typeof(byte[]), typeof(byte[]))]
        [HarmonyPrefix]
        private static void LoadBytesWithSymbols_Prefix(ref byte[] rawAssembly)
        {
            InjectBytes(ref rawAssembly);
        }
    }
}
