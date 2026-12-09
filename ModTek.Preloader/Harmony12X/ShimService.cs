using System;
using System.IO;
using System.Linq;
using ModTek.Common.AssemblyResolution;
using ModTek.Common.Utils;
using Mono.Cecil;

namespace ModTek.Preloader.Harmony12X;

// Preloads ModTek-owned Harmony shims, owns the shim cache, and registers load patches.
internal class ShimService
{
    private readonly ShimmedAssemblyCache _cache;
    private readonly bool requiresCoreClrModRewrites;

    internal static void Install(IPreloaderPlatform platform)
    {
        _ = new ShimService(platform);
    }

    private ShimService(IPreloaderPlatform platform)
    {
        Logger.Main.Log("Setting up assembly shims");
        requiresCoreClrModRewrites = platform.RequiresCoreClrModRewrites;

        Logger.Main.Log("Preloading supported Harmony shim assemblies from ModTek/lib.");
        foreach (var harmonyVersion in HarmonyVersion.SupportedVersions)
        {
            var file = AssemblyFileSets.FindAssembly(AssemblyFileSets.Lib, harmonyVersion.Name)
                ?? throw new FileNotFoundException($"Could not find Harmony assembly {harmonyVersion.Name}.dll in ModTek/lib.");
            Logger.Main.Log($"\t{FileUtils.GetRelativePath(file)}");
            var assembly = platform.LoadIntoDefaultContext(file, applyShim: false);
            if (!harmonyVersion.IsMatch(assembly.GetName().Version))
            {
                throw new Exception($"Harmony shim version {assembly.GetName().Version} does not fall within {harmonyVersion}.");
            }
        }

        _cache = new ShimmedAssemblyCache(this, platform.Resolver);
        platform.Resolver.ShimService = this;
        platform.RegisterShimPatches();
    }

    // The shim step for one assembly: relinks old Harmony references and, where the runtime enforces access checks,
    // adds IgnoresAccessChecksTo and rewrites CoreCLR-incompatible metadata (32BITREQUIRED, <Module>-nested types).
    // True when the definition changed.
    internal bool TryShimAssembly(AssemblyDefinition assemblyDefinition, bool isModAssembly)
    {
        var relinked = TryRelinkHarmonyReference(assemblyDefinition);
        var applyModRewrites = isModAssembly && requiresCoreClrModRewrites;
        var accessGranted = applyModRewrites && AccessChecksRewriter.AddIgnoresAccessChecksTo(assemblyDefinition);
        var coreClrCompat = applyModRewrites && CoreClrCompatRewriter.Patch(assemblyDefinition);
        return relinked || accessGranted || coreClrCompat;
    }

    private bool TryRelinkHarmonyReference(AssemblyDefinition assemblyDefinition)
    {
        // has harmony ref
        var harmonyReference = assemblyDefinition.MainModule.AssemblyReferences
            .SingleOrDefault(a => a.Name == "0Harmony");
        if (harmonyReference == null)
        {
            // Logger.Log($"Assembly {assemblyDefinition.Name.Name} has no harmony reference.");
            return false;
        }

        // find compatible shim
        var compatibleHarmonyAssembly = HarmonyVersion.SupportedVersions.FirstOrDefault(h => h.IsMatch(harmonyReference.Version));
        if (compatibleHarmonyAssembly == null)
        {
            Logger.Main.Log($"Assembly {assemblyDefinition.Name.Name} has no compatible shim to be relinked to for harmony {harmonyReference.Version}.");
            return false;
        }

        if (compatibleHarmonyAssembly.Name == "0Harmony")
        {
            // Logger.Log($"Assembly {assemblyDefinition.Name.Name} already uses latest harmony.");
            return false;
        }

        // replace ref
        Logger.Main.Log($"Assembly {assemblyDefinition.Name.Name} using 0Harmony@{harmonyReference.Version} is being relinked to {compatibleHarmonyAssembly.Name}.");
        harmonyReference.Name = compatibleHarmonyAssembly.Name;
        return true;
    }

    internal void InjectShimIfNecessary(ref string path)
    {
        path = _cache.GetPathToShimmedAssembly(path);
    }

    internal void InjectShimIfNecessary(ref byte[] rawAssembly)
    {
        // TODO implement caching if needed
        // probably a checksum -> (no shimming necessary || path to shimmed assembly)
        using var stream = new MemoryStream(rawAssembly, false);
        using var definition = AssemblyDefinition.ReadAssembly(stream);
        var name = definition.Name.Name;
        if (name.StartsWith("DMDASM.") || name == "MonoMod.Utils.GetManagedSizeHelper")
        {
            return;
        }

        var begin = DateTime.Now;
        if (!TryShimAssembly(definition, isModAssembly: true))
        {
            return;
        }

        using (var newStream = new MemoryStream(rawAssembly.Length * 2))
        {
            definition.Write(newStream);
            rawAssembly = newStream.ToArray();
        }

        var text = $"Loading shimmed assembly {name} from memory";
        text += $", shimming took {(DateTime.Now - begin).TotalSeconds:#0.000}s";
        text += ".";
        Logger.Main.Log(text);
    }
}
