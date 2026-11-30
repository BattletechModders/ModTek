using System.IO;
using System.Reflection;

namespace ModTek.Common.Globals;

internal static class Paths
{
    // Common paths

    // Linux:
    // BATTLETECH/Mods/ModTek/lib/ModTek.Common.dll
    // BATTLETECH/BattleTech_Data/Managed
    // Mac:
    // BATTLETECH/BattleTech.app/Contents/Resources/Mods/ModTek/lib/ModTek.Common.dll
    // BATTLETECH/BattleTech.app/Contents/Resources/Data/Managed
    //  run.sh on Mac should create a symlink from BattleTech_Data -> Data
    // Windows:
    // BATTLETECH\Mods\ModTek\lib\ModTek.Common.dll
    // BATTLETECH\BattleTech_Data\Managed
    // Unity 7 CoreCLR:
    // BATTLETECH\Managed
    internal static readonly string BaseDirectory = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location)!, "..", "..", ".."));
    // Mac has Data, but we have a symlink from BattleTech_Data to Data anyway.
    // Unity 7 CoreCLR places Managed directly under the game root beside BattleTech.exe.
    internal static readonly string ManagedDirectory = ResolveManagedDirectory();

    private static string ResolveManagedDirectory()
    {
        var rootManaged = Path.Combine(BaseDirectory, "Managed");
        if (File.Exists(Path.Combine(rootManaged, "Assembly-CSharp.dll")))
        {
            return rootManaged;
        }
        var macManaged = Path.Combine(BaseDirectory, "Data", "Managed");
        if (File.Exists(Path.Combine(macManaged, "Assembly-CSharp.dll")))
        {
            return macManaged;
        }
        return Path.Combine(BaseDirectory, "BattleTech_Data", "Managed");
    }

    internal static readonly string ModsDirectory = Path.Combine(BaseDirectory, "Mods");
    internal static readonly string ModTekDirectory = Path.Combine(ModsDirectory, "ModTek");
    internal static readonly string DotModTekDirectory = Path.Combine(ModsDirectory, ".modtek");

    // Preloader & InjectorRunner paths
    internal static readonly string GameMainAssemblyFile = Path.Combine(ManagedDirectory, "Assembly-CSharp.dll");
    internal static readonly string InjectorsDirectory = Path.Combine(ModTekDirectory, "Injectors");
    internal static readonly string PreloaderConfigFile = Path.Combine(ModTekDirectory, "ModTekPreloader.config.json");
    internal static readonly string PreloaderConfigDefaultsFile = Path.Combine(ModTekDirectory, "ModTekPreloader.config.help.json");
    internal static readonly string AssembliesOverrideDirectory = Path.Combine(ModTekDirectory, "AssembliesOverride");
    internal static readonly string ModTekLibDirectory = Path.Combine(ModTekDirectory, "lib");
    internal static readonly string HarmonyLogFile = Path.Combine(DotModTekDirectory, "HarmonyFileLog.log");
    internal static readonly string PreloaderLogFile = Path.Combine(DotModTekDirectory, "ModTekPreloader.log");
    internal static readonly string InjectorRunnerLogFile = Path.Combine(DotModTekDirectory, "ModTekInjectorRunner.log");
    internal static readonly string PreloaderLockFile = Path.Combine(DotModTekDirectory, "ModTekPreloader.lock");
    internal static readonly string AssembliesInjectedDirectory = Path.Combine(DotModTekDirectory, "AssembliesInjected");
    internal static readonly string InjectionCacheManifestFile = Path.Combine(AssembliesInjectedDirectory, "_Manifest.csv");
    internal static readonly string AssembliesShimmedDirectory = Path.Combine(DotModTekDirectory, "AssembliesShimmed");
    internal static readonly string ShimmedCacheManifestFile = Path.Combine(AssembliesShimmedDirectory, "_Manifest.csv");
    internal static readonly string AssembliesLoadedLogPath = Path.Combine(DotModTekDirectory, "assemblies_loaded.log");
    internal static readonly string AssembliesLoadedDirectory = Path.Combine(DotModTekDirectory, "AssembliesLoaded");
}
