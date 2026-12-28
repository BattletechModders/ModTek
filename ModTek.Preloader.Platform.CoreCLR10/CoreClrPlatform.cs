using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using ModTek.Common.Utils;
using ModTek.Preloader.AssemblyResolution;
using ModTek.Preloader.Harmony12X;

namespace ModTek.Preloader;

internal class CoreClrPlatform : IPreloaderPlatform
{
    private readonly AssemblyResolver _resolver;
    private bool _resolverInstalled;

    private CoreClrPlatform(AssemblyResolver resolver)
    {
        _resolver = resolver;
    }

    internal static void Run()
    {
        var resolver = new AssemblyResolver();
        var platform = new CoreClrPlatform(resolver);
        platform.InstallResolver();
        RunCore(platform);
    }

    // JIT resolves assembly references when compiling a method, before its code runs; keep this no-inlined so the
    // caller's assembly setup runs first.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void RunCore(CoreClrPlatform platform)
    {
        Loader.Preloader.Run(platform);
    }

    private void InstallResolver()
    {
        if (_resolverInstalled)
        {
            return;
        }
        _resolverInstalled = true;
        AssemblyLoadContext.Default.Resolving += Resolve;
    }

    private Assembly Resolve(AssemblyLoadContext context, AssemblyName assemblyName)
    {
        return _resolver.Resolve(
            assemblyName,
            (path, _) => context.LoadFromAssemblyPath(path)
        );
    }

    public bool RequiresCoreClrModRewrites => true;

    public AssemblyResolver Resolver => _resolver;

    public void RunInjectors()
    {
        InjectorsLoadContext.Run();
    }

    public void RegisterShimPatches()
    {
        CoreClrShimPatches.Register(_resolver);
        CoreClrInliningPrescanner.Setup();
    }

    public Assembly LoadIntoDefaultContext(string file, bool applyShim = true)
    {
        if (applyShim)
        {
            _resolver.InjectShimIfNecessary(ref file);
        }
        else
        {
            file = Path.GetFullPath(file);
        }
        var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(file);
        _resolver.RegisterPreloaded(assembly);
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
