using System;
using System.IO;
using System.Reflection;
using ModTek.Common;
using ModTek.Injectors;

namespace ModTek.Preloader;

internal class InjectorsAppDomain : MarshalByRefObject
{
    private const string ModTekInjectorsDomainName = "ModTekInjectorsDomain";

    internal static void Run(string mono472Directory, string libDirectory)
    {
        // this AppDomain allows us to unload all dlls used by the Injectors
        // also it enforces isolation to allow running injectors during project build time
        var setup = new AppDomainSetup();
        if (TryGetPrivateBinPath(AppDomain.CurrentDomain.BaseDirectory, mono472Directory, out var mono472Relative)
            && TryGetPrivateBinPath(AppDomain.CurrentDomain.BaseDirectory, libDirectory, out var libRelative))
        {
            // for some reason InjectorRunner can't find itself within the newly created AppDomain otherwise
            setup.PrivateBinPath = mono472Relative + ";" + libRelative;
        }
        else
        {
            // the lib directory is not below the process base directory (e.g. a test host), so probe it directly
            setup.ApplicationBase = libDirectory;
            setup.PrivateBinPath = Path.GetFileName(mono472Directory);
        }

        var domain = AppDomain.CreateDomain(ModTekInjectorsDomainName, null, setup);
        try
        {
            var @this = (InjectorsAppDomain)domain.CreateInstance(
                    typeof(InjectorsAppDomain).Assembly.FullName,
                    // ReSharper disable once AssignNullToNotNullAttribute
                    typeof(InjectorsAppDomain).FullName
                )
                .Unwrap();

            @this.RunInjectors(mono472Directory, libDirectory);
        }
        finally
        {
            AppDomain.Unload(domain);
        }
    }

    private sealed class Mono472InjectorAssemblyLoader(string platformLibDirectory) : IInjectorAssemblyLoader
    {
        public string PlatformLibDirectory { get; } = platformLibDirectory;

        public Assembly LoadInjectorAssembly(string path)
        {
            return Assembly.LoadFile(path);
        }
    }

    // PrivateBinPath is documented as relative to the application base, Mono tolerated the old absolute value
    private static bool TryGetPrivateBinPath(string baseDirectory, string directory, out string relative)
    {
        var baseUri = new Uri(baseDirectory.EndsWith(Path.DirectorySeparatorChar.ToString()) ? baseDirectory : baseDirectory + Path.DirectorySeparatorChar);
        var directoryUri = new Uri(directory.EndsWith(Path.DirectorySeparatorChar.ToString()) ? directory : directory + Path.DirectorySeparatorChar);
        if (!string.Equals(baseUri.Scheme, directoryUri.Scheme, StringComparison.OrdinalIgnoreCase))
        {
            relative = null;
            return false;
        }

        relative = Uri.UnescapeDataString(baseUri.MakeRelativeUri(directoryUri).ToString());
        if (relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative))
        {
            relative = null;
            return false;
        }

        relative = relative.Replace('/', Path.DirectorySeparatorChar).TrimEnd(Path.DirectorySeparatorChar);
        return true;
    }

    private void RunInjectors(string mono472Directory, string libDirectory)
    {
        new Mono472AssemblyResolver(mono472Directory, libDirectory).Install();
        Runner.Run(new Mono472InjectorAssemblyLoader(mono472Directory));
    }
}