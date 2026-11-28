using System;
using System.IO;
using System.Reflection;
#if NET
using System.Runtime.Loader;
#endif
using HarmonyLib;
using ModTek.Common.Globals;
using ModTek.Common.Logging;
using ModTek.Preloader.Loader;

namespace ModTek.Preloader.Harmony12X;

internal static class ShimInjectorPatches
{
    private static DynamicShimInjector _shimInjector;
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
#if NETFRAMEWORK
        if (IsMono)
        {
            harmony.PatchAll(typeof(AssemblyLoadPatches));
        }
        else
        {
            harmony.PatchAll(typeof(MicrosoftAssemblyLoadPatches));
        }
        if (Config.Instance.Harmony12XFakeAssemblyLocationEnabled)
        {
            if (IsMono)
            {
                harmony.PatchAll(typeof(AssemblyLocationPatch));
            }
            else
            {
                harmony.PatchAll(typeof(MicrosoftRuntimeAssemblyLocationPatch));
            }
        }
#else
        harmony.PatchAll(typeof(AssemblyLoadPatches));
        if (Config.Instance.Harmony12XFakeAssemblyLocationEnabled)
        {
            harmony.PatchAll(typeof(AssemblyLocationPatch));
        }
#endif
        AssemblyOriginalPathTracker.SetupAssemblyResolve();
    }

#if NETFRAMEWORK
    private static readonly bool IsMono = Type.GetType("Mono.Runtime") != null;
#endif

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
#if NET
            // never shim the preloader's own dependencies
            if (assemblyFile.StartsWith(Paths.ModTekLibDirectory))
            {
                return;
            }
#endif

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
        if (AssemblyOriginalPathTracker.TryGetLocation(assembly.GetName().Name, out var path))
        {
            result = path;
            return false;
        }
        return true;
    }

    // nesting avoids this being loaded by Utilities.BuildExtensionMethodCacheForType
    private static class AssemblyLoadPatches
    {
#if NETFRAMEWORK
        [HarmonyPatch(typeof(Assembly), nameof(Assembly.LoadFrom), typeof(string), typeof(bool))]
        [HarmonyPrefix]
        private static void LoadFrom_Prefix(ref string assemblyFile)
        {
            InjectPath(ref assemblyFile);
        }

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
            try
            {
                _shimInjector.InjectShimIfNecessary(ref rawAssembly);
            }
            catch (Exception e)
            {
                Logger.Main.Log("Exception injecting shim: " + e);
            }
        }
#else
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
#endif
    }

#if NETFRAMEWORK
    // Microsoft's CLR has no Assembly.LoadFrom(string, bool) or AppDomain.LoadAssembly* overloads
    private static class MicrosoftAssemblyLoadPatches
    {
        [HarmonyPatch(typeof(Assembly), nameof(Assembly.LoadFrom), typeof(string))]
        [HarmonyPrefix]
        private static void LoadFrom_Prefix(ref string assemblyFile)
        {
            InjectPath(ref assemblyFile);
        }
    }
#endif

#if NETFRAMEWORK
    // Microsoft's CLR RuntimeAssembly overrides Assembly.Location, so the base patch alone has no effect there
    private static class MicrosoftRuntimeAssemblyLocationPatch
    {
        private static MethodBase TargetMethod()
        {
            var runtimeAssembly = Type.GetType("System.Reflection.RuntimeAssembly");
            return runtimeAssembly?.GetProperty("Location", BindingFlags.Public | BindingFlags.Instance)?.GetGetMethod();
        }

        [HarmonyPatch]
        [HarmonyPrefix]
        private static bool Location(Assembly __instance, ref string __result)
        {
            return FakeLocation(__instance, ref __result);
        }
    }
#endif

    private static class AssemblyLocationPatch
    {
#if NETFRAMEWORK
        // allow mods to think they are still loaded from their original location
        // hopefully doesn't mess up dnSpy
        [HarmonyPatch(typeof(Assembly), nameof(Assembly.Location), MethodType.Getter)]
        [HarmonyPrefix]
        private static bool Location(Assembly __instance, ref string __result)
        {
            return FakeLocation(__instance, ref __result);
        }
#else
        // on CoreCLR the getter that actually runs is RuntimeAssembly's override
        private static MethodBase TargetMethod()
        {
            var runtimeAssembly = Type.GetType("System.Reflection.RuntimeAssembly");
            return runtimeAssembly?.GetProperty("Location", BindingFlags.Public | BindingFlags.Instance)?.GetGetMethod();
        }

        [HarmonyPatch]
        [HarmonyPrefix]
        private static bool Location(Assembly __instance, ref string __result)
        {
            return FakeLocation(__instance, ref __result);
        }
#endif

    }
}
