using System.IO;
using System.Runtime.CompilerServices;

namespace ModTek.Preloader;

public static class PlatformEntry
{
    // Called reflectively by Doorstop.Entrypoint. This method must not touch any type from
    // shared lib/ (ModTek.Common, ModTek.Injectors) before Mono472AssemblyResolver is installed,
    // because Doorstop's dll_search_path_override points only to lib/mono472.
    public static void Run()
    {
        var mono472Dir = Path.GetDirectoryName(typeof(PlatformEntry).Assembly.Location);
        var libDir = Path.GetFullPath(Path.Combine(mono472Dir, ".."));
        new Mono472AssemblyResolver(mono472Dir, libDir).Install();
        RunCore(mono472Dir, libDir);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void RunCore(string mono472Dir, string libDir)
    {
        Loader.Preloader.Run(new Mono472Platform(mono472Dir, libDir));
    }
}

