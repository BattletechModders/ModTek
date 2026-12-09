using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using ModTek.Common;
using ModTek.Common.Utils;
using ModTek.Preloader.Harmony12X;

namespace ModTek.Preloader;

// Runtime adapter for Unity Mono.
internal class Mono472Platform : IPreloaderPlatform
{
    private DynamicShimInjector _shimInjector;

    internal static void Run()
    {
        new Mono472AssemblyResolver().Install();
        RunCore();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void RunCore()
    {
        Loader.Preloader.Run(new Mono472Platform());
    }

    public bool EnforcesAccessChecks => false;

    public void RunInjectors()
    {
        InjectorsAppDomain.Run();
    }

    public void RegisterShimPatches(DynamicShimInjector shimInjector)
    {
        _shimInjector = shimInjector;
        Mono472ShimPatches.Register(shimInjector);
        AssemblyOriginalPathTracker.SetupAssemblyResolve(this);
    }

    public Assembly LoadResolvedOriginalAssembly(string assemblyPath)
    {
        return Assembly.LoadFrom(assemblyPath);
    }

    public void RegisterAdditionalOriginalPathResolvers(Func<AssemblyName, Func<string, Assembly>, Assembly> tryResolve)
    {
    }

    public Assembly LoadIntoDefaultContext(string file, bool applyShim = true)
    {
        if (applyShim && _shimInjector != null)
        {
            _shimInjector.InjectShimIfNecessary(ref file);
        }
        return Assembly.LoadFile(file);
    }

    public bool ShouldTrackAssembly(Assembly assembly)
    {
        return !assembly.ReflectionOnly;
    }

    public string GetAssemblyShortcutTargetUri(Assembly assembly)
    {
        var actualLocation = assembly.GetLoadedLocation();
        return Path.IsPathRooted(actualLocation) ? new Uri(actualLocation).AbsoluteUri : null;
    }

    public IEnumerable<string> GetLoadedAssemblyDisplayEntries()
    {
        return AppDomain.CurrentDomain.GetAssemblies()
            .Select(AssemblyLocationUtils.GetLoadedLocation)
            .Where(l => !string.IsNullOrWhiteSpace(l))
            .Select(FileUtils.GetRelativePath);
    }
}
