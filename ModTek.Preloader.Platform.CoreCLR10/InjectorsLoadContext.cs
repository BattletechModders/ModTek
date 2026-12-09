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
    internal InjectorsLoadContext() : base("ModTekInjectors", isCollectible: true) { }

    public IReadOnlyCollection<string> AlreadyLoadedAssemblies => AppDomain.CurrentDomain.GetAssemblies()
        .Select(a => a.GetName().Name)
        .Where(name => !string.IsNullOrEmpty(name))
        .ToArray();

    public Assembly LoadInjectorAssembly(string path)
    {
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

        // Let the default context provide framework assemblies, including for sibling lookups.
        if (CoreClrAssemblyResolver.IsBclAssembly(name))
        {
            return null;
        }
        // Use the same shared .NET Standard dependency lookup as Mono and MSBuild.
        var path = InjectorAssemblyResolver.FindDependency(name);
        if (path != null)
        {
            return LoadFromAssemblyPath(path);
        }

        // CoreCLR may still resolve a missing dependency through the default load context.
        return null;
    }

    internal static void Run()
    {
        var weakContext = RunInContext();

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
    private static WeakReference RunInContext()
    {
        var context = new InjectorsLoadContext();
        try
        {
            var injectorsPath = InjectorAssemblyResolver.FindDependency("ModTek.Injectors")
                ?? throw new FileNotFoundException("Could not find ModTek.Injectors.dll in shared lib.");
            var injectorsAssembly = context.LoadFromAssemblyPath(injectorsPath);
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
