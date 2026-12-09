using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using ModTek.Common;
using ModTek.Common.Globals;
using ModTek.Injectors;

namespace ModTek.Preloader;

internal class InjectorsAppDomain : MarshalByRefObject
{
    private const string ModTekInjectorsDomainName = "ModTekInjectorsDomain";

    internal static void Run()
    {
        var rootLoadedAssemblies = AppDomain.CurrentDomain.GetAssemblies()
            .Select(a => a.GetName().Name)
            .Where(name => !string.IsNullOrEmpty(name))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        // this AppDomain allows us to unload all dlls used by the Injectors
        // also it enforces isolation to allow running injectors during project build time
        var setup = new AppDomainSetup
        {
            ApplicationBase = Paths.ModTekLibDirectory,
            // Embedded Unity Mono leaves SetupInformation.ConfigurationFile null, which breaks XmlSerializer in ModTekSimpleInjector
            ConfigurationFile = AppDomain.CurrentDomain.SetupInformation.ConfigurationFile
                ?? Path.Combine(Paths.ModTekLibDirectory, "ModTek.Injectors.config")
        };

        var domain = AppDomain.CreateDomain(ModTekInjectorsDomainName, null, setup);
        try
        {
            var @this = (InjectorsAppDomain)domain.CreateInstanceFrom(
                    typeof(InjectorsAppDomain).Assembly.Location,
                    // ReSharper disable once AssignNullToNotNullAttribute
                    typeof(InjectorsAppDomain).FullName
                )
                .Unwrap();

            @this.RunInjectors(rootLoadedAssemblies);
        }
        finally
        {
            AppDomain.Unload(domain);
        }
    }

    private sealed class Mono472InjectorAssemblyLoader(IReadOnlyCollection<string> alreadyLoadedAssemblies) : IInjectorAssemblyLoader
    {
        public IReadOnlyCollection<string> AlreadyLoadedAssemblies { get; } = alreadyLoadedAssemblies;

        public Assembly LoadInjectorAssembly(string path)
        {
            return Assembly.LoadFile(path);
        }
    }

    private void RunInjectors(string[] alreadyLoadedAssemblies)
    {
        AppDomain.CurrentDomain.AssemblyResolve += InjectorAssemblyResolver.Resolve;
        RunInjectorsCore(alreadyLoadedAssemblies);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void RunInjectorsCore(string[] alreadyLoadedAssemblies)
    {
        Runner.Run(new Mono472InjectorAssemblyLoader(alreadyLoadedAssemblies));
    }
}
