using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ModTek.Common;
using ModTek.Injectors;

namespace ModTek.Preloader;

internal class InjectorsAppDomain : MarshalByRefObject
{
    private const string ModTekInjectorsDomainName = "ModTekInjectorsDomain";

    internal static void Run(string mono472Directory, string libDirectory)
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
            ApplicationBase = libDirectory,
            PrivateBinPath = Path.GetFileName(mono472Directory),
            // Embedded Unity Mono leaves SetupInformation.ConfigurationFile null, which breaks XmlSerializer in ModTekSimpleInjector
            ConfigurationFile = AppDomain.CurrentDomain.SetupInformation.ConfigurationFile
                ?? Path.Combine(libDirectory, "ModTek.Injectors.config")
        };

        var domain = AppDomain.CreateDomain(ModTekInjectorsDomainName, null, setup);
        try
        {
            var @this = (InjectorsAppDomain)domain.CreateInstance(
                    typeof(InjectorsAppDomain).Assembly.FullName,
                    // ReSharper disable once AssignNullToNotNullAttribute
                    typeof(InjectorsAppDomain).FullName
                )
                .Unwrap();

            @this.RunInjectors(mono472Directory, libDirectory, rootLoadedAssemblies);
        }
        finally
        {
            AppDomain.Unload(domain);
        }
    }

    private sealed class Mono472InjectorAssemblyLoader(
        AssemblyDirectoryLayout directoryLayout,
        IReadOnlyCollection<string> alreadyLoadedAssemblies
    ) : IInjectorAssemblyLoader
    {
        public AssemblyDirectoryLayout DirectoryLayout { get; } = directoryLayout;

        public IReadOnlyCollection<string> AlreadyLoadedAssemblies { get; } = alreadyLoadedAssemblies;

        public Assembly LoadInjectorAssembly(string path)
        {
            return Assembly.LoadFile(path);
        }
    }

    private void RunInjectors(string mono472Directory, string libDirectory, string[] alreadyLoadedAssemblies)
    {
        new Mono472AssemblyResolver(mono472Directory, libDirectory).Install();
        Runner.Run(new Mono472InjectorAssemblyLoader(AssemblyDirectoryLayout.ForMono472(mono472Directory), alreadyLoadedAssemblies));
    }
}