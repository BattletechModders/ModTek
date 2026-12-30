using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ModTek.Common.AssemblyResolution;
using ModTek.Common.Globals;
using ModTek.Common.Utils;
using ModTek.Preloader.Harmony12X;
using ModTek.Preloader.Shimmers;

namespace ModTek.Preloader.Loader;

internal static class Preloader
{
    internal static void Run(IPreloaderPlatform platform)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            Logger.Main.Log($"Unhandled exception: {args.ExceptionObject}");
        };
        Logger.Main.Log($"Preloader v{GitVersionInformation.InformationalVersion} ({GitVersionInformation.CommitDate})");
        PrintPaths();
        SingleInstanceEnforcer.Enforce();
        Cleaner.Clean();
        AssemblyTracker.Setup(platform);

        // the config file is an injection cache input, make sure it exists before the injectors hash their inputs
        _ = Config.Instance;

        platform.RunInjectors();

        Logger.Main.Log("Note that when preloading assemblies of the same name, the first one loaded wins.");
        ShimmerService.Install(platform);
        platform.Resolver.EnableInjected();
        PreloadAssemblies(platform);
        PreloadModTek(platform);

        platform.GetLoadedAssemblyDisplayEntries().LogAsList("Assemblies loaded:");
    }

    // Unity force-loads Managed DLLs via LoadFromAssemblyPath, bypassing Default.Resolving.
    // Preload assemblies that resolve to a higher-priority path, but leave plain Managed assemblies to Unity.
    private static void PreloadAssemblies(IPreloaderPlatform platform)
    {
        var loaded = new HashSet<string>(
            AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetName().Name),
            StringComparer.OrdinalIgnoreCase
        );
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var orderedNames = new List<string>();
        AddAssemblyNames(Paths.AssembliesInjectedDirectory, names, orderedNames);
        AddAssemblyNames(Paths.ManagedDirectory, names, orderedNames);

        foreach (var name in orderedNames)
        {
            if (loaded.Contains(name))
            {
                continue;
            }
            var resolved = platform.Resolver.FindAssemblyPath(name);
            if (resolved == null || AssemblyFileSets.Contains(resolved, AssemblyFileSets.Managed))
            {
                continue;
            }
            Logger.Main.Log($"Preloading {name} from `{FileUtils.GetRelativePath(resolved)}`.");
            platform.LoadIntoDefaultContext(resolved);
            loaded.UnionWith(AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetName().Name));
        }
    }

    private static void AddAssemblyNames(string directory, HashSet<string> names, List<string> orderedNames)
    {
        if (!Directory.Exists(directory))
        {
            return;
        }
        foreach (var file in Directory.GetFiles(directory, "*.dll").OrderBy(p => p, StringComparer.Ordinal))
        {
            var name = AssemblyFileSets.NormalizeAssemblyName(Path.GetFileNameWithoutExtension(file));
            if (names.Add(name))
            {
                orderedNames.Add(name);
            }
        }
    }

    private static void PreloadModTek(IPreloaderPlatform platform)
    {
        var file = Path.Combine(Paths.ModTekLibDirectory, "ModTek.dll");
        Logger.Main.Log($"Preloading ModTek from `{FileUtils.GetRelativePath(file)}`:");
        platform.LoadIntoDefaultContext(file);
    }

    private static void PrintPaths()
    {
        Logger.Main.Log($"{nameof(Paths.GameMainAssemblyFile)}: {Paths.GameMainAssemblyFile}");
        Logger.Main.Log($"{nameof(Paths.ModTekDirectory)}: {Paths.ModTekDirectory}");
    }
}