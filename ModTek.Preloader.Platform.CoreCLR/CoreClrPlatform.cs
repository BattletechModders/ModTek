using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using ModTek.Common.Utils;
using ModTek.Preloader.Harmony12X;

namespace ModTek.Preloader;

internal class CoreClrPlatform : IPreloaderPlatform
{
    private readonly string _net10Directory;
    private readonly string _libDirectory;
    private DynamicShimInjector _shimInjector;

    internal CoreClrPlatform(string net10Directory, string libDirectory)
    {
        _net10Directory = net10Directory;
        _libDirectory = libDirectory;
        AssemblyUtils.ActualLocationProvider = ShimInjectorPatches.GetUnpatchedLocation;
    }

    public void RunInjectors()
    {
        InjectorsLoadContext.Run(_net10Directory, _libDirectory);
    }

    public void RegisterShimPatches(DynamicShimInjector shimInjector)
    {
        _shimInjector = shimInjector;
        ShimInjectorPatches.Register(shimInjector);
        AssemblyOriginalPathTracker.SetupAssemblyResolve(this);
    }

    public void SetupAssemblyOriginalPathResolve()
    {
        AppDomain.CurrentDomain.AssemblyResolve += (_, args) =>
        {
            try
            {
                var resolvingName = new AssemblyName(args.Name);
                if (AssemblyOriginalPathTracker.TryGetLocation(resolvingName.Name, out var assemblyPath))
                {
                    Logger.Main.Log($"Found assembly {resolvingName.Name} at {assemblyPath}.");
                    return AssemblyLoadContext.Default.LoadFromAssemblyPath(assemblyPath);
                }
            }
            catch (Exception e)
            {
                Logger.Main.Log($"Error when resolving assembly {args.Name}: {e}");
            }
            return null;
        };

        // Assembly.LoadFile creates an isolated load context on CoreCLR, so resolve siblings into the default one
        AssemblyLoadContext.Default.Resolving += (context, resolvingName) =>
        {
            try
            {
                if (AssemblyOriginalPathTracker.TryGetLocation(resolvingName.Name, out var assemblyPath))
                {
                    Logger.Main.Log($"Found assembly {resolvingName.Name} at {assemblyPath}.");
                    return context.LoadFromAssemblyPath(assemblyPath);
                }
            }
            catch (Exception e)
            {
                Logger.Main.Log($"Error when resolving assembly {resolvingName.Name}: {e}");
            }
            return null;
        };
    }

    public string GetHarmonyAssemblyDirectory(string assemblyName)
    {
        // prefer the net10 variant when there is one (0Harmony); the Harmony 1.x shims only exist in lib
        return File.Exists(Path.Combine(_net10Directory, $"{assemblyName}.dll"))
            ? _net10Directory
            : _libDirectory;
    }

    public IReadOnlyList<string> GetAdditionalCecilSearchDirectories()
    {
        return new[] { _net10Directory };
    }

    public Assembly LoadIntoDefaultContext(string file, bool applyShim = true)
    {
        if (applyShim && _shimInjector != null)
        {
            _shimInjector.InjectShimIfNecessary(ref file);
        }
        var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(file);
        CoreClrAssemblyResolver.Register(assembly);
        return assembly;
    }

    public void LockFile(FileStream stream)
    {
        // FileStream.Lock throws PlatformNotSupportedException on macOS under CoreCLR; FileShare.None already uses flock there
        if (!OperatingSystem.IsMacOS())
        {
            stream.Lock(0, 0);
        }
    }

    public bool ShouldTrackAssembly(Assembly assembly)
    {
        // never root an assembly loaded into the collectible injectors context, it would block unloading
        return AssemblyLoadContext.GetLoadContext(assembly)?.IsCollectible != true;
    }

    public string GetAssemblyShortcutTargetUri(Assembly assembly)
    {
        var actualLocation = ShimInjectorPatches.GetUnpatchedLocation(assembly);
        return Path.IsPathRooted(actualLocation) ? new Uri(actualLocation).AbsoluteUri : null;
    }

    public IEnumerable<string> GetLoadedAssemblyDisplayEntries()
    {
        return AppDomain.CurrentDomain.GetAssemblies()
            .Select(AssemblyUtils.GetLocationOrName)
            .Where(l => !string.IsNullOrWhiteSpace(l));
    }
}
