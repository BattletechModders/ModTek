using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Serialization;
using Mono.Cecil;

namespace ModTekPatchGuardInjector;

// Guards configured game methods with NoInlining + AggressiveOptimization before load so CoreCLR tiered
// compilation and inlining do not drop their Harmony patches on targets the existing HarmonyPatch prescanner
// cannot cover. Every ModTekPatchGuardInjector.*.xml in the injector folder is processed in sorted order;
// entries accumulate, so duplicate and overlapping targets are fine.
internal static class Injector
{
    public static void Inject(IAssemblyResolver resolver)
    {
        if (Environment.Version.Major < 5)
        {
            Console.WriteLine("Skipping ModTekPatchGuardInjector: not running on CoreCLR");
            return;
        }

        var baseDirectory = Path.GetDirectoryName(typeof(Injector).Assembly.Location);
        var files = Directory.GetFiles(baseDirectory, "ModTekPatchGuardInjector.*.xml");
        Array.Sort(files, StringComparer.Ordinal);
        if (files.Length == 0)
        {
            Console.WriteLine($"No `ModTekPatchGuardInjector.*.xml` files found in `{baseDirectory}`");
            return;
        }

        var serializer = new XmlSerializer(typeof(PatchGuardConfig));
        var assemblies = new Dictionary<string, AssemblyDefinition>(StringComparer.Ordinal);
        foreach (var file in files)
        {
            var fileName = Path.GetFileName(file);
            Console.WriteLine($"Processing patch guard entries in `{fileName}`");

            PatchGuardConfig config;
            try
            {
                using var reader = new StreamReader(file);
                config = (PatchGuardConfig)serializer.Deserialize(reader);
            }
            catch (Exception e)
            {
                Console.WriteLine($"Failed to read `{fileName}`: {e.Message}");
                continue;
            }

            if (config?.GuardMember is not { Length: > 0 })
            {
                continue;
            }

            foreach (var entry in config.GuardMember)
            {
                ApplyEntry(resolver, assemblies, entry);
            }
        }
    }

    private static void ApplyEntry(IAssemblyResolver resolver, Dictionary<string, AssemblyDefinition> assemblies, GuardMember entry)
    {
        if (string.IsNullOrWhiteSpace(entry.ToType) || entry.ToType.StartsWith("example", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(entry.InAssembly))
        {
            Console.WriteLine($"GuardMember missing InAssembly; skipping {entry}");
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
                Guard(method, entry);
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
            Guard(method, entry);
        }
    }

    private static void Guard(MethodDefinition method, GuardMember entry)
    {
        // not in older Cecil enums
        const MethodImplAttributes AggressiveOptimization = (MethodImplAttributes)0x200;
        Console.WriteLine($"Guarding Harmony patch target {method.DeclaringType?.FullName}.{method.Name} from `{entry}`");
        method.ImplAttributes |= MethodImplAttributes.NoInlining | AggressiveOptimization;
    }
}
