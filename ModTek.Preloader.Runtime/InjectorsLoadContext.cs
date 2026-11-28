#if NET
using System;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using ModTek.Common.Globals;

namespace ModTek.Preloader;

// Collectible replacement for InjectorsAppDomain on CoreCLR. Everything the injectors touch
// (Mono.Cecil, ModTek.Injectors, ModTek.Common, injector assemblies) is loaded in this context so
// it can be unloaded after the injection phase.
internal sealed class InjectorsLoadContext : AssemblyLoadContext
{
    private readonly string _net10Directory;
    private readonly string _libDirectory;
    private string _injectorDirectory;

    internal InjectorsLoadContext(string net10Directory, string libDirectory) : base("ModTekInjectors", isCollectible: true)
    {
        _net10Directory = net10Directory;
        _libDirectory = libDirectory;
    }

    internal Assembly LoadInjectorAssembly(string path)
    {
        _injectorDirectory = Path.GetDirectoryName(path);
        return LoadFromAssemblyPath(path);
    }

    protected override Assembly Load(AssemblyName assemblyName)
    {
        var name = assemblyName.Name;
        if (string.IsNullOrEmpty(name))
        {
            return null;
        }

        var path = Path.Combine(_net10Directory, name + ".dll");
        if (File.Exists(path))
        {
            return LoadFromAssemblyPath(path);
        }

        // never shadow CoreCLR's own netstandard facade
        if (!string.Equals(name, "netstandard", StringComparison.OrdinalIgnoreCase))
        {
            path = Path.Combine(_libDirectory, name + ".dll");
            if (File.Exists(path))
            {
                return LoadFromAssemblyPath(path);
            }
        }

        if (_injectorDirectory != null)
        {
            path = Path.Combine(_injectorDirectory, name + ".dll");
            if (File.Exists(path))
            {
                return LoadFromAssemblyPath(path);
            }
        }

        return null;
    }

    internal static void Run()
    {
        var libDirectory = Paths.ModTekLibDirectory;
        var net10Directory = Path.Combine(libDirectory, "net10");
        var weakContext = RunInContext(net10Directory, libDirectory);

        for (var i = 0; i < 10 && weakContext.IsAlive; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        if (weakContext.IsAlive)
        {
            Logger.Main.Log("Injectors load context is still alive after unloading.");
        }
        else
        {
            Logger.Main.Log("Injectors load context unloaded.");
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference RunInContext(string net10Directory, string libDirectory)
    {
        var context = new InjectorsLoadContext(net10Directory, libDirectory);
        try
        {
            var injectorsAssembly = context.LoadFromAssemblyPath(Path.Combine(libDirectory, "ModTek.Injectors.dll"));
            var runner = injectorsAssembly.GetType("ModTek.Injectors.Runner", throwOnError: true);
            var run = runner.GetMethod(
                "Run",
                BindingFlags.NonPublic | BindingFlags.Static,
                null,
                new[] { typeof(Func<string, Assembly>) },
                null
            );
            if (run == null)
            {
                throw new MissingMethodException(runner.FullName, "Run(Func<string, Assembly>)");
            }

            var loadInjectorAssembly = new Func<string, Assembly>(context.LoadInjectorAssembly);
            run.Invoke(null, new object[] { loadInjectorAssembly });
        }
        finally
        {
            context.Unload();
        }
        return new WeakReference(context);
    }
}
#endif
