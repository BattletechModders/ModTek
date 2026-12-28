using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using ModTek.Common.Utils;
using ModTek.Preloader.AssemblyResolution;
using ModTek.Preloader.Harmony12X;

namespace ModTek.Preloader;

// Runtime adapter for Unity Mono.
internal class Mono472Platform : IPreloaderPlatform
{
    private readonly AssemblyResolver _resolver;

    private Mono472Platform(AssemblyResolver resolver)
    {
        _resolver = resolver;
    }

    internal static void Run()
    {
        var resolver = new AssemblyResolver();
        var platform = new Mono472Platform(resolver);
        AppDomain.CurrentDomain.AssemblyResolve += platform.Resolve;
        RunCore(platform);
    }

    // JIT resolves assembly references when compiling a method, before its code runs; keep this no-inlined so the
    // caller's assembly setup runs first.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void RunCore(Mono472Platform platform)
    {
        Loader.Preloader.Run(platform);
    }

    private Assembly Resolve(object sender, ResolveEventArgs args)
    {
        return _resolver.Resolve(
            new AssemblyName(args.Name),
            (path, sourceDirectory) => sourceDirectory == null
                ? Assembly.LoadFrom(path)
                : Assembly.LoadFile(path)
        );
    }

    public bool RequiresCoreClrModRewrites => false;

    public AssemblyResolver Resolver => _resolver;

    public void RunInjectors()
    {
        InjectorsAppDomain.Run();
    }

    public void RegisterShimPatches()
    {
        Mono472ShimPatches.Register(_resolver);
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
        var assembly = Assembly.LoadFile(file);
        _resolver.RegisterPreloaded(assembly);
        return assembly;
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
