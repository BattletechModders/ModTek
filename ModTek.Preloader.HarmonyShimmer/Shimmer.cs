using System;
using System.Linq;
using System.Reflection;
using Mono.Cecil;

namespace ModTek.Preloader.HarmonyShimmer;

public static class Shimmer
{
    // keep in sync with ModTek.Preloader.Platform.CoreCLR10/CoreClrNoInliningHarmonyAttributeScanner.cs
    private static readonly HarmonyShimVersion[] SupportedVersions =
    [
        // older harmony, only used by few mods
        new("0Harmony109", new Version(1, 0), new Version(1, 1)),
        // current harmony as provided by HBS and ModTek by default
        new("0Harmony12", new Version(1, 1), new Version(1, 3)),
        // newer HarmonyX versions are highly compatible with older HarmonyX versions, shimming would be mostly unnecessary
        new("0Harmony", new Version(2, 1), new Version(2, 99))
    ];

    public static void Initialize()
    {
        Console.WriteLine("Preloading supported Harmony shim assemblies from ModTek/lib.");
        foreach (var harmonyVersion in SupportedVersions)
        {
            var assembly = Assembly.Load(new AssemblyName(harmonyVersion.Name));
            Console.WriteLine($"\t{harmonyVersion.Name}@{assembly.GetName().Version}");
            if (!harmonyVersion.IsMatch(assembly.GetName().Version))
            {
                throw new Exception($"Harmony shim version {assembly.GetName().Version} does not fall within {harmonyVersion}.");
            }
        }
    }

    public static bool Shim(AssemblyDefinition assembly)
    {
        var harmonyReference = assembly.MainModule.AssemblyReferences
            .SingleOrDefault(a => a.Name == "0Harmony");
        if (harmonyReference == null)
        {
            return false;
        }

        var compatibleHarmonyAssembly = SupportedVersions.FirstOrDefault(h => h.IsMatch(harmonyReference.Version));
        if (compatibleHarmonyAssembly == null)
        {
            Console.WriteLine($"Assembly {assembly.Name.Name} has no compatible shim to be relinked to for harmony {harmonyReference.Version}.");
            return false;
        }

        if (compatibleHarmonyAssembly.Name == "0Harmony")
        {
            return false;
        }

        Console.WriteLine($"Assembly {assembly.Name.Name} using 0Harmony@{harmonyReference.Version} is being relinked to {compatibleHarmonyAssembly.Name}.");
        harmonyReference.Name = compatibleHarmonyAssembly.Name;
        return true;
    }

    private sealed class HarmonyShimVersion(string name, Version lowerBoundInclusive, Version upperBoundExclusive)
    {
        internal string Name { get; } = name;

        internal bool IsMatch(Version version)
        {
            return lowerBoundInclusive <= version && version < upperBoundExclusive;
        }

        public override string ToString()
        {
            return $"{Name}@[{lowerBoundInclusive},{upperBoundExclusive})";
        }
    }
}
