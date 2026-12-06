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

    private void RunInjectors(string mono472Directory, string libDirectory)
    {
        new Mono472AssemblyResolver(mono472Directory, libDirectory).Install();
        Runner.Run(new Mono472InjectorAssemblyLoader(mono472Directory));
    }
}