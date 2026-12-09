using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using ModTek.Common;
using ModTek.Common.Utils;
using ModTek.Preloader.Harmony12X;

namespace ModTek.Preloader;

internal class CoreClrPlatform : IPreloaderPlatform
{
    private readonly CoreClrAssemblyResolver _assemblyResolver;
    private DynamicShimInjector _shimInjector;

    internal CoreClrPlatform(CoreClrAssemblyResolver assemblyResolver)
    {
        _assemblyResolver = assemblyResolver;
    }

    internal static void Run()
    {
        var resolver = new CoreClrAssemblyResolver();
        resolver.Install();
        RunCore(resolver);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void RunCore(CoreClrAssemblyResolver resolver)
    {
        Loader.Preloader.Run(new CoreClrPlatform(resolver));
    }

    public bool EnforcesAccessChecks => true;

    public void RunInjectors()
    {
        InjectorsLoadContext.Run();
    }

    public void RegisterShimPatches(DynamicShimInjector shimInjector)
    {
        _shimInjector = shimInjector;
        CoreClrShimPatches.Register(shimInjector);
        CoreClrInliningPrescanner.Setup();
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
        var actualLocation = assembly.GetLoadedLocation();
        return Path.IsPathRooted(actualLocation) ? new Uri(actualLocation).AbsoluteUri : null;
    }

    public IEnumerable<string> GetLoadedAssemblyDisplayEntries()
    {
        return AppDomain.CurrentDomain.GetAssemblies()
            .Select(AssemblyUtils.GetLocationOrName)
            .Where(l => !string.IsNullOrWhiteSpace(l));
    }
}
