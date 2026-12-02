using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ModTek.Common.Globals;
using ModTek.Common.Utils;
using ModTek.Preloader.Harmony12X;

namespace ModTek.Preloader;

internal class FrameworkPlatform : IPreloaderPlatform
{
    public void RunInjectors()
    {
        InjectorsAppDomain.Run();
    }

    public void RegisterShimPatches(DynamicShimInjector shimInjector)
    {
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
                    return Assembly.LoadFile(assemblyPath);
                }
            }
            catch (Exception e)
            {
                Logger.Main.Log($"Error when resolving assembly {args.Name}: {e}");
            }
            return null;
        };
    }

    public string GetHarmonyAssemblyDirectory(string assemblyName)
    {
        return Paths.ModTekLibDirectory;
    }

    public IReadOnlyList<string> GetAdditionalCecilSearchDirectories()
    {
        return Array.Empty<string>();
    }

    public Assembly LoadIntoDefaultContext(string file, bool applyShim = true)
    {
        return Assembly.LoadFile(file);
    }

    public void LockFile(FileStream stream)
    {
        // this should be supported on every platform
        stream.Lock(0, 0);
    }

    public bool ShouldTrackAssembly(Assembly assembly)
    {
        return !assembly.ReflectionOnly;
    }

    public string GetAssemblyShortcutTargetUri(Assembly assembly)
    {
        return Path.IsPathRooted(assembly.Location) ? new Uri(assembly.CodeBase).AbsoluteUri : null;
    }

    public IEnumerable<string> GetLoadedAssemblyDisplayEntries()
    {
        return AppDomain.CurrentDomain.GetAssemblies()
            .Select(a => a.CodeBase)
            .Where(l => !string.IsNullOrWhiteSpace(l))
            .Select(FileUtils.GetRelativePath);
    }
}
