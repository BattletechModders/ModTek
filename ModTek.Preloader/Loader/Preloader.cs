using System;
using System.IO;
using System.Linq;
using ModTek.Common.Globals;
using ModTek.Common.Utils;
using ModTek.Preloader.Harmony12X;

namespace ModTek.Preloader.Loader;

internal static class Preloader
{
    internal static void Run(IPreloaderPlatform platform)
    {
        Logger.Main.Log($"Preloader v{GitVersionInformation.InformationalVersion} ({GitVersionInformation.CommitDate})");
        PrintPaths();
        SingleInstanceEnforcer.Enforce(platform);
        Cleaner.Clean();
        AssemblyTracker.Setup(platform);

        // the config file is an injection cache input, make sure it exists before the injectors hash their inputs
        _ = Config.Instance;

        platform.RunInjectors();

        Logger.Main.Log("Note that when preloading assemblies of the same name, the first one loaded wins.");
        DynamicShimInjector.Setup(platform);
        PreloadAssembliesInjected(platform);
        PreloadAssembliesOverride(platform);
        PreloadModTek(platform);

        platform.GetLoadedAssemblyDisplayEntries().LogAsList("Assemblies loaded:");
    }

    private static void PreloadAssembliesInjected(IPreloaderPlatform platform)
    {
        Logger.Main.Log($"Preloading injected assemblies from `{FileUtils.GetRelativePath(Paths.AssembliesInjectedDirectory)}`:");
        foreach (var file in Injectors.Runner.GetInjectedPaths().OrderBy(p => p))
        {
            Logger.Main.Log($"\t{Path.GetFileName(file)}");
            platform.LoadIntoDefaultContext(file);
        }
    }

    private static void PreloadAssembliesOverride(IPreloaderPlatform platform)
    {
        if (!Directory.Exists(Paths.AssembliesOverrideDirectory))
        {
            return;
        }

        Logger.Main.Log($"Preloading override assemblies from `{FileUtils.GetRelativePath(Paths.AssembliesOverrideDirectory)}`:");
        foreach (var file in Directory.GetFiles(Paths.AssembliesOverrideDirectory, "*.dll").OrderBy(p => p))
        {
            Logger.Main.Log($"\t{Path.GetFileName(file)}");
            platform.LoadIntoDefaultContext(file);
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