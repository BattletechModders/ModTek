using System.Collections.Generic;
using System.IO;
using System.Reflection;
using ModTek.Preloader.Harmony12X;

namespace ModTek.Preloader;

// Everything the shared preloader code needs from the runtime it runs on. Each platform build supplies one
// implementation, so the shared code itself needs no conditional compilation.
internal interface IPreloaderPlatform
{
    void RunInjectors();

    void RegisterShimPatches(DynamicShimInjector shimInjector);

    void SetupAssemblyOriginalPathResolve();

    string GetHarmonyAssemblyDirectory(string assemblyName);

    IReadOnlyList<string> GetAdditionalCecilSearchDirectories();

    Assembly LoadIntoDefaultContext(string file, bool applyShim = true);

    void LockFile(FileStream stream);

    bool ShouldTrackAssembly(Assembly assembly);

    string GetAssemblyShortcutTargetUri(Assembly assembly);

    IEnumerable<string> GetLoadedAssemblyDisplayEntries();
}
