using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using ModTek.Common.Globals;
using ModTek.Common.Utils;

namespace ModTek.Preloader.Loader;

// useful for debugging
internal static class AssemblyTracker
{
    private static readonly HashSet<Assembly> s_assembliesLoaded = new();

    internal static void Setup(IPreloaderPlatform platform)
    {
        File.WriteAllText(Paths.AssembliesLoadedLogPath, "Loaded assemblies:");
        FileUtils.SetupCleanDirectory(Paths.AssembliesLoadedDirectory);

        AppDomain.CurrentDomain.AssemblyLoad += (_, args) =>
        {
            try
            {
                ProcessAssembly(args.LoadedAssembly, platform);
            }
            catch (Exception e)
            {
                Logger.Main.Log($"Error during OnCurrentDomainOnAssemblyLoad event with assembly={args.LoadedAssembly}: {e}");
            }
        };

        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            ProcessAssembly(assembly, platform);
        }
    }

    private static void ProcessAssembly(Assembly assembly, IPreloaderPlatform platform)
    {
        if (!platform.ShouldTrackAssembly(assembly))
        {
            return;
        }

        if (!s_assembliesLoaded.Add(assembly))
        {
            return;
        }

        var locationOrName = AssemblyUtils.GetLocationOrName(assembly);
        File.AppendAllText(Paths.AssembliesLoadedLogPath, CSharpUtils.AsTextListLine(locationOrName));

        if (assembly.IsDynamic)
        {
            return;
        }

        var targetPath = platform.GetAssemblyShortcutTargetUri(assembly);
        if (string.IsNullOrEmpty(targetPath))
        {
            return;
        }
        var linkPath = Path.Combine(Paths.AssembliesLoadedDirectory, assembly.GetName().Name + ".dll.url");
        File.WriteAllText(
            linkPath,
            $"""
[InternetShortcut]
URL={targetPath}
"""
        );
    }
}
