using System.Collections.Generic;
using System.Reflection;
using ModTek.Preloader.AssemblyResolution;

namespace ModTek.Preloader;

// Everything the shared preloader code needs from the runtime it runs on. Each platform build supplies one
// implementation, so the shared code itself needs no conditional compilation.
internal interface IPreloaderPlatform
{
    AssemblyResolver Resolver { get; }

    void RunInjectors();

    void RegisterShimPatches();

    Assembly LoadIntoDefaultContext(string file, bool applyShim = true);

    bool ShouldTrackAssembly(Assembly assembly);

    string GetAssemblyShortcutTargetUri(Assembly assembly);

    IEnumerable<string> GetLoadedAssemblyDisplayEntries();
}
