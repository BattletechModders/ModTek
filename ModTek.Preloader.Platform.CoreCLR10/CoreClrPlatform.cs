using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using ModTek.Common;
using ModTek.Common.Utils;
using ModTek.Preloader.Harmony12X;

namespace ModTek.Preloader;

internal class CoreClrPlatform : IPreloaderPlatform
{
    private readonly CoreClrAssemblyResolver _assemblyResolver;
    private readonly string _coreClrLibDirectory;
    private readonly string _libDirectory;
    private DynamicShimInjector _shimInjector;

    internal CoreClrPlatform(CoreClrAssemblyResolver assemblyResolver, string coreClrLibDirectory, string libDirectory)
    {
        _assemblyResolver = assemblyResolver;
        _coreClrLibDirectory = coreClrLibDirectory;
        _libDirectory = libDirectory;
        DirectoryLayout = AssemblyDirectoryLayout.ForCoreClr10(coreClrLibDirectory);
        AssemblyUtils.ActualLocationProvider = ShimInjectorPatchesBase.GetUnpatchedLocation;
    }

    public AssemblyDirectoryLayout DirectoryLayout { get; }

    public bool EnforcesAccessChecks => true;

    public void RunInjectors()
    {
        InjectorsLoadContext.Run(_coreClrLibDirectory, _libDirectory);
    }

    public void RegisterShimPatches(DynamicShimInjector shimInjector)
    {
        _shimInjector = shimInjector;
        new ShimInjectorPatches().Register(shimInjector);
        AssemblyOriginalPathTracker.SetupAssemblyResolve(this);
    }

    public Assembly LoadResolvedOriginalAssembly(string assemblyPath)
    {
        return AssemblyLoadContext.Default.LoadFromAssemblyPath(assemblyPath);
    }

    public void RegisterAdditionalOriginalPathResolvers(Func<AssemblyName, Func<string, Assembly>, Assembly> tryResolve)
    {
        // Assembly.LoadFile creates an isolated load context on CoreCLR, so resolve siblings into the default one
        AssemblyLoadContext.Default.Resolving += (context, resolvingName) => tryResolve(resolvingName, context.LoadFromAssemblyPath);
    }

    public Assembly LoadIntoDefaultContext(string file, bool applyShim = true)
    {
        if (applyShim && _shimInjector != null)
        {
            _shimInjector.InjectShimIfNecessary(ref file);
        }
        var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(file);
        _assemblyResolver.Register(assembly);
        return assembly;
    }

    public bool ShouldTrackAssembly(Assembly assembly)
    {
        // never root an assembly loaded into the collectible injectors context, it would block unloading
        return AssemblyLoadContext.GetLoadContext(assembly)?.IsCollectible != true;
    }

    public string GetAssemblyShortcutTargetUri(Assembly assembly)
    {
        var actualLocation = ShimInjectorPatchesBase.GetUnpatchedLocation(assembly);
        return Path.IsPathRooted(actualLocation) ? new Uri(actualLocation).AbsoluteUri : null;
    }

    public IEnumerable<string> GetLoadedAssemblyDisplayEntries()
    {
        return AppDomain.CurrentDomain.GetAssemblies()
            .Select(AssemblyUtils.GetLocationOrName)
            .Where(l => !string.IsNullOrWhiteSpace(l));
    }
}
