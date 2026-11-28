#if NETFRAMEWORK
using System;
using System.IO;
using ModTek.Common.Globals;
using ModTek.Injectors;

namespace ModTek.Preloader;

internal class InjectorsAppDomain : MarshalByRefObject
{
    private const string ModTekInjectorsDomainName = "ModTekInjectorsDomain";

    internal static void Run()
    {
        // this AppDomain allows us to unload all dlls used by the Injectors
        // also it enforces isolation to allow running injectors during project build time
        var setup = new AppDomainSetup();
        if (TryGetPrivateBinPath(AppDomain.CurrentDomain.BaseDirectory, Paths.ModTekLibDirectory, out var privateBinPath))
        {
            // for some reason InjectorRunner can't find itself within the newly created AppDomain otherwise
            setup.PrivateBinPath = privateBinPath;
        }
        else
        {
            // the lib directory is not below the process base directory (e.g. a test host), so probe it directly
            setup.ApplicationBase = Paths.ModTekLibDirectory;
        }

        var domain = AppDomain.CreateDomain(ModTekInjectorsDomainName, null, setup);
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
        Runner.Run();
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
        Runner.Run();
    }
}
#endif
