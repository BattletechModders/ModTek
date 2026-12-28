using System;
using System.IO;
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
        // Assemblies loaded in the game AppDomain are visible only there. Create the policy before
        // entering the injector domain so the injector resolver can still enforce read-only protection.
        var writePolicy = InjectorWritePolicy.CreateForCurrentAppDomain();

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

            @this.RunInjectors(writePolicy);
        }
        finally
        {
            AppDomain.Unload(domain);
        }
    }

    private sealed class Mono472InjectorAssemblyLoader : IInjectorAssemblyLoader
    {
        public Assembly LoadInjectorAssembly(string path)
        {
            return Assembly.LoadFile(path);
        }
    }

    private void RunInjectors(InjectorWritePolicy writePolicy)
    {
        AppDomain.CurrentDomain.AssemblyResolve += InjectorAssemblyResolver.Resolve;
        RunInjectorsCore(writePolicy);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void RunInjectorsCore(InjectorWritePolicy writePolicy)
    {
        Runner.Run(new Mono472InjectorAssemblyLoader(), writePolicy);
    }
}
