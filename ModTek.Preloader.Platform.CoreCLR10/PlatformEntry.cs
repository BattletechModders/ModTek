using System.IO;
using System.Runtime.CompilerServices;

namespace ModTek.Preloader;

public static class PlatformEntry
{
    // Called reflectively by Doorstop.Entrypoint. This method must not touch any type that pulls in
    // Harmony/MonoMod/Cecil/ModTek.Common before the CoreCLR resolver is installed.
    public static void Run()
    {
        // this assembly lives in <lib>/coreclr10 on CoreCLR, <lib> is its parent
        var coreClrLibDir = Path.GetDirectoryName(typeof(PlatformEntry).Assembly.Location);
        var libDir = Path.GetFullPath(Path.Combine(coreClrLibDir, ".."));
        var resolver = new CoreClrAssemblyResolver(coreClrLibDir, libDir);
        resolver.Install();
        RunCore(resolver, coreClrLibDir, libDir);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void RunCore(CoreClrAssemblyResolver resolver, string coreClrLibDir, string libDir)
    {
        Loader.Preloader.Run(new CoreClrPlatform(resolver, coreClrLibDir, libDir));
    }
}
