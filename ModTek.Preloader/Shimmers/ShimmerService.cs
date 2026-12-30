using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ModTek.Common.Globals;
using ModTek.Common.Logging;
using ModTek.Common.Utils;
using Mono.Cecil;

namespace ModTek.Preloader.Shimmers;

internal class ShimmerService
{
    private readonly ShimmedAssemblyCache _cache;
    private readonly List<ShimmerEntry> _shimmers = new();

    private sealed class ShimmerEntry
    {
        internal string Name;
        internal Func<AssemblyDefinition, bool> Shim;
    }

    internal static void Install(IPreloaderPlatform platform)
    {
        _ = new ShimmerService(platform);
    }

    private ShimmerService(IPreloaderPlatform platform)
    {
        Logger.Main.Log("Setting up assembly shimmers");
        LoadShimmers(platform);

        _cache = new ShimmedAssemblyCache(this, platform.Resolver);
        platform.Resolver.ShimmerService = this;
        platform.RegisterShimPatches();
    }

    private void LoadShimmers(IPreloaderPlatform platform)
    {
        Logger.Main.Log($"Searching shimmer assemblies in `{FileUtils.GetRelativePath(Paths.ShimmersDirectory)}`:");
        if (!Directory.Exists(Paths.ShimmersDirectory))
        {
            return;
        }

        foreach (var shimmerPath in Directory.GetFiles(Paths.ShimmersDirectory, "*Shimmer.dll").OrderBy(p => p))
        {
            SearchShimmerEntrypointAndLoad(platform, shimmerPath);
        }
    }

    private void SearchShimmerEntrypointAndLoad(IPreloaderPlatform platform, string shimmerPath)
    {
        Logger.Main.Log($"\t{Path.GetFileName(shimmerPath)}");
        Assembly shimmerAssembly;
        try
        {
            shimmerAssembly = platform.LoadIntoDefaultContext(shimmerPath, applyShim: false);
        }
        catch (Exception ex)
        {
            Logger.Main.Log("\t\tShimmer assembly could not be loaded (not netstandard2.0?)" + ex);
            return;
        }

        var foundEntrypoint = false;
        foreach (var type in GetLoadableTypes(shimmerAssembly))
        {
            if (type.Name != "Shimmer")
            {
                continue;
            }

            var shimMethod = type.GetMethod(
                "Shim",
                BindingFlags.Public | BindingFlags.Static,
                null,
                [typeof(AssemblyDefinition)],
                null
            );
            if (shimMethod == null || shimMethod.ReturnType != typeof(bool))
            {
                continue;
            }

            foundEntrypoint = true;
            var shim = (Func<AssemblyDefinition, bool>)shimMethod.CreateDelegate(typeof(Func<AssemblyDefinition, bool>));
            InvokeInitialize(type, shimmerAssembly.GetName().Name);
            _shimmers.Add(new ShimmerEntry
            {
                Name = shimmerAssembly.GetName().Name,
                Shim = shim
            });
            break;
        }

        if (!foundEntrypoint)
        {
            Logger.Main.Log("\t\tNo public static bool Shim(AssemblyDefinition) entrypoint found.");
        }
    }

    private static void InvokeInitialize(Type type, string name)
    {
        var initializeMethod = type.GetMethod(
            "Initialize",
            BindingFlags.Public | BindingFlags.Static,
            null,
            Type.EmptyTypes,
            null
        );
        if (initializeMethod == null || initializeMethod.ReturnType != typeof(void))
        {
            return;
        }

        var initialize = (Action)initializeMethod.CreateDelegate(typeof(Action));
        ConsoleInvocation.Run(Logger.Main, "Shimmer", name, initialize);
    }

    private static IEnumerable<Type> GetLoadableTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException e)
        {
            return e.Types.Where(t => t != null);
        }
    }

    // The shimmer step for one assembly. True when the definition changed.
    internal bool TryShimAssembly(AssemblyDefinition assemblyDefinition)
    {
        var changed = false;
        foreach (var shimmer in _shimmers)
        {
            changed |= InvokeShimmer(shimmer, assemblyDefinition);
        }
        return changed;
    }

    private static bool InvokeShimmer(ShimmerEntry shimmer, AssemblyDefinition assemblyDefinition)
    {
        var changed = false;
        ConsoleInvocation.Run(Logger.Main, "Shimmer", shimmer.Name, () => changed = shimmer.Shim(assemblyDefinition));
        return changed;
    }

    internal void InjectShimIfNecessary(ref string path)
    {
        path = _cache.InjectShimIfNecessary(path);
    }

    internal void InjectShimIfNecessary(ref byte[] rawAssembly)
    {
        _cache.InjectShimIfNecessary(ref rawAssembly);
    }
}
