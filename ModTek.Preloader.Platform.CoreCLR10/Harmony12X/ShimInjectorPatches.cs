using System;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using HarmonyLib;
using ModTek.Common.Globals;
using ModTek.Common.Logging;
using ModTek.Preloader.Loader;

namespace ModTek.Preloader.Harmony12X;

internal static class ShimInjectorPatches
{
    private static DynamicShimInjector _shimInjector;
    private static bool _locationPatched;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string OriginalLocation(Assembly assembly)
    {
        throw new NotImplementedException("Reverse patch stub");
    }

    internal static string GetUnpatchedLocation(Assembly assembly)
    {
        if (assembly.IsDynamic)
        {
            return string.Empty;
        }
        return _locationPatched ? OriginalLocation(assembly) : assembly.Location;
    }

    internal static void Register(DynamicShimInjector shimInjector)
    {
        _shimInjector = shimInjector;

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
        harmony.PatchAll(typeof(AssemblyLoadPatches));
        if (Config.Instance.Harmony12XFakeAssemblyLocationEnabled)
        {
            var locationGetter = AssemblyLocationPatch.GetLocationGetter();
            if (locationGetter != null)
            {
                HarmonyLib.Harmony.ReversePatch(
                    locationGetter,
                    new HarmonyMethod(typeof(ShimInjectorPatches), nameof(OriginalLocation))
                );
                _locationPatched = true;
            }
            harmony.PatchAll(typeof(AssemblyLocationPatch));
            harmony.PatchAll(typeof(AssemblyCodeBasePatch));
        }
    }

    private static void InjectPath(ref string assemblyFile)
    {
        try
        {
            if (string.IsNullOrEmpty(assemblyFile))
            {
                return;
            }

            assemblyFile = Path.GetFullPath(assemblyFile);
            if (assemblyFile.StartsWith(Paths.AssembliesShimmedDirectory))
            {
                return;
            }
            // never shim the preloader's own dependencies
            if (assemblyFile.StartsWith(Paths.ModTekLibDirectory))
            {
                return;
            }

            AssemblyOriginalPathTracker.AddAssemblyPathsInSameDirectory(assemblyFile);
            _shimInjector.InjectShimIfNecessary(ref assemblyFile);
        }
        catch (Exception e)
        {
            Logger.Main.Log("Exception injecting shim: " + e);
        }
    }

    private static bool FakeLocation(Assembly assembly, ref string result)
    {
        if (OriginalPathMetadata.TryGetOriginalPath(assembly, out var path))
        {
            result = path;
            return false;
        }
        return true;
    }

    private static bool FakeCodeBase(Assembly assembly, ref string result)
    {
        if (OriginalPathMetadata.TryGetOriginalPath(assembly, out var path))
        {
            result = new Uri(path).AbsoluteUri;
            return false;
        }
        return true;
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
            try
            {
                _shimInjector.InjectShimIfNecessary(ref rawAssembly);
            }
            catch (Exception e)
            {
                Logger.Main.Log("Exception injecting shim: " + e);
            }
        }

        [HarmonyPatch(typeof(Assembly), nameof(Assembly.Load), typeof(byte[]), typeof(byte[]))]
        [HarmonyPrefix]
        private static void LoadBytesWithSymbols_Prefix(ref byte[] rawAssembly)
        {
            try
            {
                _shimInjector.InjectShimIfNecessary(ref rawAssembly);
            }
            catch (Exception e)
            {
                Logger.Main.Log("Exception injecting shim: " + e);
            }
        }
    }

    private static class AssemblyLocationPatch
    {
        // on CoreCLR the getter that actually runs is RuntimeAssembly's override
        internal static MethodBase GetLocationGetter()
        {
            var runtimeAssembly = Type.GetType("System.Reflection.RuntimeAssembly");
            return runtimeAssembly?.GetProperty("Location", BindingFlags.Public | BindingFlags.Instance)?.GetGetMethod();
        }

        private static MethodBase TargetMethod() => GetLocationGetter();

        [HarmonyPatch]
        [HarmonyPrefix]
        private static bool Location(Assembly __instance, ref string __result)
        {
            return FakeLocation(__instance, ref __result);
        }
    }

    private static class AssemblyCodeBasePatch
    {
        private static MethodBase TargetMethod()
        {
            var runtimeAssembly = Type.GetType("System.Reflection.RuntimeAssembly");
            return runtimeAssembly?.GetProperty("CodeBase", BindingFlags.Public | BindingFlags.Instance)?.GetGetMethod();
        }

        [HarmonyPatch]
        [HarmonyPrefix]
        private static bool CodeBase(Assembly __instance, ref string __result)
        {
            return FakeCodeBase(__instance, ref __result);
        }
    }
}
