using System;
using System.Collections.Generic;
using System.Reflection;
using ModTek.Common;
using ModTek.Preloader.Harmony12X;

namespace ModTek.Preloader;

// Everything the shared preloader code needs from the runtime it runs on. Each platform build supplies one
// implementation, so the shared code itself needs no conditional compilation.
internal interface IPreloaderPlatform
{
    AssemblyDirectoryLayout DirectoryLayout { get; }

    // True where the runtime enforces member access for code built against publicized references (CoreCLR), so the
    // shim step must add IgnoresAccessChecksTo to mod assemblies; Mono skips the checks.
    bool EnforcesAccessChecks { get; }

    void RunInjectors();

    void RegisterShimPatches(DynamicShimInjector shimInjector);

    Assembly LoadResolvedOriginalAssembly(string assemblyPath);

    void RegisterAdditionalOriginalPathResolvers(Func<AssemblyName, Func<string, Assembly>, Assembly> tryResolve);

    Assembly LoadIntoDefaultContext(string file, bool applyShim = true);

    bool ShouldTrackAssembly(Assembly assembly);

    string GetAssemblyShortcutTargetUri(Assembly assembly);

    IEnumerable<string> GetLoadedAssemblyDisplayEntries();
}
