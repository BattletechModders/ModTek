using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using ModTek.Common;

namespace ModTek.Preloader;

// Collectible replacement for InjectorsAppDomain on CoreCLR. Everything the injectors touch
// (Mono.Cecil, ModTek.Injectors, injector assemblies) is loaded in this context so
// it can be unloaded after the injection phase.
internal sealed class InjectorsLoadContext : AssemblyLoadContext, IInjectorAssemblyLoader
{
    private readonly string _coreClrLibDirectory;
    private readonly string _libDirectory;
    private string _injectorDirectory;

    internal InjectorsLoadContext(string coreClrLibDirectory, string libDirectory) : base("ModTekInjectors", isCollectible: true)
    {
        _coreClrLibDirectory = coreClrLibDirectory;
        _libDirectory = libDirectory;
        DirectoryLayout = AssemblyDirectoryLayout.ForCoreClr10(coreClrLibDirectory);
    }

    public AssemblyDirectoryLayout DirectoryLayout { get; }

    public IReadOnlyCollection<string> AlreadyLoadedAssemblies => AppDomain.CurrentDomain.GetAssemblies()
        .Select(a => a.GetName().Name)
        .Where(name => !string.IsNullOrEmpty(name))
        .ToArray();

    public Assembly LoadInjectorAssembly(string path)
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

        // share ModTek.Common from Default ALC so IInjectorAssemblyLoader has a single type identity across contexts
        if (string.Equals(name, "ModTek.Common", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var path = Path.Combine(_coreClrLibDirectory, name + ".dll");
        if (File.Exists(path))
        {
            return LoadFromAssemblyPath(path);
        }

        // never shadow CoreCLR's own BCL with Mono472 facades/shims from lib
        if (!CoreClrAssemblyResolver.IsBclAssembly(name))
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

    internal static void Run(string coreClrLibDirectory, string libDirectory)
    {
        var weakContext = RunInContext(coreClrLibDirectory, libDirectory);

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
    private static WeakReference RunInContext(string coreClrLibDirectory, string libDirectory)
    {
        var context = new InjectorsLoadContext(coreClrLibDirectory, libDirectory);
        try
        {
            var injectorsAssembly = context.LoadFromAssemblyPath(Path.Combine(libDirectory, "ModTek.Injectors.dll"));
            var runner = injectorsAssembly.GetType("ModTek.Injectors.Runner", throwOnError: true);
            var run = runner.GetMethod(
                "Run",
                BindingFlags.NonPublic | BindingFlags.Static,
                null,
                new[] { typeof(IInjectorAssemblyLoader) },
                null
            );
            if (run == null)
            {
                throw new MissingMethodException(runner.FullName, "Run(IInjectorAssemblyLoader)");
            }

            run.Invoke(null, new object[] { context });
        }
        finally
        {
            context.Unload();
        }
        return new WeakReference(context);
    }
}
