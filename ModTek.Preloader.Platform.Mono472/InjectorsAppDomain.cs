using System;
using System.IO;
using System.Reflection;
using ModTek.Common;
using ModTek.Injectors;

namespace ModTek.Preloader;

internal class InjectorsAppDomain : MarshalByRefObject
{
    private const string ModTekInjectorsDomainName = "ModTekInjectorsDomain";
    private const string Mono472DirectoryDataKey = "ModTek.Mono472Directory";
    private const string LibDirectoryDataKey = "ModTek.LibDirectory";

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
        domain.SetData(Mono472DirectoryDataKey, mono472Directory);
        domain.SetData(LibDirectoryDataKey, libDirectory);
        try
        {
            if (IsMono)
            {
                var @this = (InjectorsAppDomain)domain.CreateInstance(
                        typeof(InjectorsAppDomain).Assembly.FullName,
                        // ReSharper disable once AssignNullToNotNullAttribute
                        typeof(InjectorsAppDomain).FullName
                    )
                    .Unwrap();

                @this.RunInjectors();
            }
            else
            {
                // Microsoft's CLR cannot cast the transparent proxy when the preloader assembly was
                // loaded with Assembly.LoadFrom, so run the injectors through a cross-domain callback
                domain.DoCallBack(RunInjectorsCallback);
            }
        }
        finally
        {
            AppDomain.Unload(domain);
        }
    }

    private static readonly bool IsMono = Type.GetType("Mono.Runtime") != null;

    private static void RunInjectorsCallback()
    {
        var domain = AppDomain.CurrentDomain;
        var mono472Directory = (string)domain.GetData(Mono472DirectoryDataKey);
        var libDirectory = (string)domain.GetData(LibDirectoryDataKey);
        Mono472AssemblyResolver.Install(mono472Directory, libDirectory);
        Runner.Run(new Mono472InjectorAssemblyLoader(), mono472Directory);
    }

    private sealed class Mono472InjectorAssemblyLoader : IInjectorAssemblyLoader
    {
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

    private void RunInjectors()
    {
        RunInjectorsCallback();
    }
}