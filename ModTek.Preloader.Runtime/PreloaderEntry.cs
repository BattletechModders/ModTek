using System.IO;
using System.Runtime.CompilerServices;

namespace ModTek.Preloader;

public static class PreloaderEntry
{
    // Called reflectively by Doorstop.Entrypoint. This method must not touch any type that pulls in
    // Harmony/MonoMod/Cecil/ModTek.Common before the CoreCLR resolver is installed.
    public static void Run()
    {
#if NET
        // this assembly lives in <lib>/net10 on CoreCLR, <lib> is its parent
        var net10Dir = Path.GetDirectoryName(typeof(PreloaderEntry).Assembly.Location);
        var libDir = Path.GetFullPath(Path.Combine(net10Dir, ".."));
        CoreClrAssemblyResolver.Install(net10Dir, libDir);
#endif
        RunCore();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void RunCore()
    {
        global::ModTek.Preloader.Loader.Preloader.Run();
    }
}
