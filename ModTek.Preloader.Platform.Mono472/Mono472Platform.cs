using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ModTek.Common;
using ModTek.Common.Utils;
using ModTek.Preloader.Harmony12X;

namespace ModTek.Preloader;

// Runtime adapter for Unity Mono targeting the .NET Framework 4.7.2 API (mono472).
internal class Mono472Platform : IPreloaderPlatform
{
    private readonly string _mono472Directory;
    private readonly string _libDirectory;
    private DynamicShimInjector _shimInjector;

    internal Mono472Platform(string mono472Directory, string libDirectory)
    {
        _mono472Directory = mono472Directory;
        _libDirectory = libDirectory;
        DirectoryLayout = AssemblyDirectoryLayout.ForMono472(mono472Directory);
        AssemblyUtils.ActualLocationProvider = ShimInjectorPatchesBase.GetUnpatchedLocation;
    }

    public AssemblyDirectoryLayout DirectoryLayout { get; }

    public bool EnforcesAccessChecks => false;

    public void RunInjectors()
    {
        InjectorsAppDomain.Run(_mono472Directory, _libDirectory);
    }

    public void RegisterShimPatches(DynamicShimInjector shimInjector)
    {
        _shimInjector = shimInjector;
        new ShimInjectorPatches().Register(shimInjector);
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
        var actualLocation = ShimInjectorPatchesBase.GetUnpatchedLocation(assembly);
        return Path.IsPathRooted(actualLocation) ? new Uri(actualLocation).AbsoluteUri : null;
    }

    public IEnumerable<string> GetLoadedAssemblyDisplayEntries()
    {
        return AppDomain.CurrentDomain.GetAssemblies()
            .Select(ShimInjectorPatchesBase.GetUnpatchedLocation)
            .Where(l => !string.IsNullOrWhiteSpace(l))
            .Select(FileUtils.GetRelativePath);
    }
}
