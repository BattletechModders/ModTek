using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Serialization;
using Mono.Cecil;

namespace ModTekNoInliningInjector;

// Applies NoInlining + AggressiveOptimization to configured game methods before load so CoreCLR tiered
// compilation and inlining do not drop their Harmony patches on targets the existing HarmonyPatch prescanner
// cannot cover. Every ModTekNoInliningInjector.*.xml in the injector folder is processed in sorted order;
// entries accumulate, so duplicate and overlapping targets are fine.
internal static class Injector
{
    public static void Inject(IAssemblyResolver resolver)
    {
        if (Environment.Version.Major < 5)
        {
            Console.WriteLine("Skipping ModTekNoInliningInjector: not running on CoreCLR");
            return;
        }

        var baseDirectory = Path.GetDirectoryName(typeof(Injector).Assembly.Location);
        var files = Directory.GetFiles(baseDirectory, "ModTekNoInliningInjector.*.xml");
        Array.Sort(files, StringComparer.Ordinal);
        if (files.Length == 0)
        {
            Console.WriteLine($"No `ModTekNoInliningInjector.*.xml` files found in `{baseDirectory}`");
            return;
        }

        var serializer = new XmlSerializer(typeof(NoInliningConfig));
        var assemblies = new Dictionary<string, AssemblyDefinition>(StringComparer.Ordinal);
        foreach (var file in files)
        {
            var fileName = Path.GetFileName(file);
            Console.WriteLine($"Processing NoInlining targets in `{fileName}`");

            NoInliningConfig config;
            try
            {
                using var reader = new StreamReader(file);
                config = (NoInliningConfig)serializer.Deserialize(reader);
            }
            catch (Exception e)
            {
                Console.WriteLine($"Failed to read `{fileName}`: {e.Message}");
                continue;
            }

            if (config?.NoInliningTarget is not { Length: > 0 })
            {
                continue;
            }

            foreach (var entry in config.NoInliningTarget)
            {
                ApplyEntry(resolver, assemblies, entry);
            }
        }
    }

    private static void ApplyEntry(IAssemblyResolver resolver, Dictionary<string, AssemblyDefinition> assemblies, NoInliningTarget entry)
    {
        if (string.IsNullOrWhiteSpace(entry.ToType) || entry.ToType.StartsWith("example", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(entry.InAssembly))
        {
            Console.WriteLine($"NoInliningTarget missing InAssembly; skipping {entry}");
            return;
        }

        var assemblyName = entry.InAssembly;
        if (!assemblies.TryGetValue(assemblyName, out var assembly))
        {
            assembly = resolver.Resolve(new AssemblyNameReference(assemblyName, null), new ReaderParameters { ReadWrite = true });
            if (assembly == null)
            {
                Console.WriteLine($"Unable to resolve assembly {assemblyName}; skipping {entry}");
                return;
            }
            assemblies[assemblyName] = assembly;
        }

        var type = assembly.MainModule.GetType(entry.ToType);
        if (type == null)
        {
            Console.WriteLine($"Type {entry.ToType} not found; left as it is");
            return;
        }

        if (!string.IsNullOrEmpty(entry.Name))
        {
            var methods = type.Methods.Where(m => m.HasBody && m.Name == entry.Name).ToList();
            if (methods.Count == 0)
            {
                Console.WriteLine($"Method {entry.ToType}.{entry.Name} not found; left as it is");
                return;
            }
            foreach (var method in methods)
            {
                ApplyNoInlining(method, entry);
            }
            return;
        }

        var typeMethods = type.Methods.Where(m => m.HasBody).ToList();
        if (typeMethods.Count == 0)
        {
            Console.WriteLine($"Type {entry.ToType} has no methods with a body; left as it is");
            return;
        }
        foreach (var method in typeMethods)
        {
            ApplyNoInlining(method, entry);
        }
    }

    private static void ApplyNoInlining(MethodDefinition method, NoInliningTarget entry)
    {
        // not in older Cecil enums
        const MethodImplAttributes AggressiveOptimization = (MethodImplAttributes)0x200;
        Console.WriteLine($"Applying NoInlining to {method.DeclaringType?.FullName}.{method.Name} from `{entry}`");
        method.ImplAttributes |= MethodImplAttributes.NoInlining | AggressiveOptimization;
    }
}
