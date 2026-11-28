using System;
using System.IO;
using System.Linq;
using System.Reflection;
#if NET
using System.Runtime.Loader;
#endif
using ModTek.Common.Globals;
using ModTek.Common.Utils;
using ModTek.Preloader.Harmony12X;

namespace ModTek.Preloader.Loader;

internal static class Preloader
{
    internal static void Run()
    {
        Logger.Main.Log($"Preloader v{GitVersionInformation.InformationalVersion} ({GitVersionInformation.CommitDate})");
        PrintPaths();
        SingleInstanceEnforcer.Enforce();
        Cleaner.Clean();
        AssemblyTracker.Setup();

        // the config file is an injection cache input, make sure it exists before the injectors hash their inputs
        _ = Config.Instance;

        InjectorsIsolator.Run();

        Logger.Main.Log("Note that when preloading assemblies of the same name, the first one loaded wins.");
        DynamicShimInjector.Setup();
        PreloadAssembliesInjected();
        PreloadAssembliesOverride();
        PreloadModTek();

#if NET
        AppDomain.CurrentDomain.GetAssemblies()
            .Select(AssemblyUtils.GetLocationOrName)
            .Where(l => !string.IsNullOrWhiteSpace(l))
            .LogAsList("Assemblies loaded:");
#else
        AppDomain.CurrentDomain.GetAssemblies()
            .Select(a => a.CodeBase)
            .Where(l => !string.IsNullOrWhiteSpace(l))
            .Select(FileUtils.GetRelativePath)
            .LogAsList("Assemblies loaded:");
#endif
    }

    // Loads an assembly into the default load context, so it wins over the Managed directory.
    // On CoreCLR, the assembly is run through the Harmony shim injector first.
    internal static Assembly LoadIntoDefaultContext(string file, bool applyShim = true)
    {
#if NET
        if (applyShim)
        {
            DynamicShimInjector.Instance.InjectShimIfNecessary(ref file);
        }
        var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(file);
        CoreClrAssemblyResolver.Register(assembly);
        return assembly;
#else
        return Assembly.LoadFile(file);
#endif
    }

    private static void PreloadAssembliesInjected()
    {
        Logger.Main.Log($"Preloading injected assemblies from `{FileUtils.GetRelativePath(Paths.AssembliesInjectedDirectory)}`:");
        foreach (var file in Injectors.Runner.GetInjectedPaths().OrderBy(p => p))
        {
            Logger.Main.Log($"\t{Path.GetFileName(file)}");
            LoadIntoDefaultContext(file);
        }
    }

    private static void PreloadAssembliesOverride()
    {
        if (!Directory.Exists(Paths.AssembliesOverrideDirectory))
        {
            return;
        }

        Logger.Main.Log($"Preloading override assemblies from `{FileUtils.GetRelativePath(Paths.AssembliesOverrideDirectory)}`:");
        foreach (var file in Directory.GetFiles(Paths.AssembliesOverrideDirectory, "*.dll").OrderBy(p => p))
        {
            Logger.Main.Log($"\t{Path.GetFileName(file)}");
            LoadIntoDefaultContext(file);
        }
    }

    private static void PreloadModTek()
    {
        var file = Path.Combine(Paths.ModTekLibDirectory, "ModTek.dll");
        Logger.Main.Log($"Preloading ModTek from `{FileUtils.GetRelativePath(file)}`:");
        LoadIntoDefaultContext(file);
    }

    private static void PrintPaths()
    {
        Logger.Main.Log($"{nameof(Paths.GameMainAssemblyFile)}: {Paths.GameMainAssemblyFile}");
        Logger.Main.Log($"{nameof(Paths.ModTekDirectory)}: {Paths.ModTekDirectory}");
    }
}
