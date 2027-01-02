using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using ModTek.Common.Globals;
using ModTek.Preloader.AssemblyResolution;
using ModTek.Preloader.Utils;
using Mono.Cecil;

namespace ModTek.Preloader;

// Scans ModTek.dll and mod DLLs under Mods/ metadata-only for declarative [HarmonyPatch] targets.
internal static class CoreClrNoInliningHarmonyAttributeScanner
{
    // keep in sync with ModTek.Preloader.HarmonyShimmer/Shimmer.cs
    private static readonly string[] HarmonyAssemblyNames = ["0Harmony109", "0Harmony12", "0Harmony"];

    internal sealed class TypeSpec
    {
        internal string FullName;
        internal string AssemblyName;
        internal int ArrayRank; // 0 = not array, >0 = array rank
        internal bool IsByRef;
        internal bool IsPointer;
        internal TypeSpec Element;
        internal TypeSpec[] GenericArgs;
    }

    internal struct PatchTargetSpec
    {
        internal TypeSpec DeclaringType;
        internal string DeclaringTypeName;
        internal string MethodName;
        internal MethodType? MethodType;
        internal TypeSpec[] ArgumentTypes;
        internal ArgumentType[] ArgumentVariations;
        internal bool IsPatchAll;
    }

    internal sealed class ScanResult
    {
        internal readonly Dictionary<string, List<PatchTargetSpec>> SpecsByAssembly = new(StringComparer.OrdinalIgnoreCase);
        internal readonly List<PatchTargetSpec> UnscopedSpecs = new();
        internal int ScannedAssemblies;
        internal int SpecCount;
    }

    internal static ScanResult Scan()
    {
        var result = new ScanResult();

        using var resolver = AssemblyResolver.CreateReadOnlyMonoCecilResolver();

        string currentModDirectory = null;
        resolver.ResolveFailure += (_, reference) =>
        {
            if (currentModDirectory == null)
            {
                return null;
            }

            var candidate = Path.Combine(currentModDirectory, reference.Name + ".dll");
            return File.Exists(candidate)
                ? AssemblyDefinition.ReadAssembly(candidate, new ReaderParameters { ReadingMode = ReadingMode.Deferred, AssemblyResolver = resolver })
                : null;
        };
        var readerParams = new ReaderParameters { ReadingMode = ReadingMode.Deferred, AssemblyResolver = resolver };
        foreach (var dllPath in EnumerateModAssemblies())
        {
            currentModDirectory = Path.GetDirectoryName(dllPath);
            result.ScannedAssemblies++;
            result.SpecCount += ScanAssembly(dllPath, readerParams, result);
        }

        return result;
    }

    // Walks Mods/ with kernel-filtered GetFiles
    private static IEnumerable<string> EnumerateModAssemblies()
    {
        if (!Directory.Exists(Paths.ModsDirectory))
        {
            yield break;
        }

        foreach (var directory in Directory.GetDirectories(Paths.ModsDirectory))
        {
            if (string.Equals(Path.GetFileName(directory), ".modtek", StringComparison.Ordinal))
            {
                continue;
            }

            foreach (var file in Directory.GetFiles(directory, "*.dll", SearchOption.AllDirectories))
            {
                yield return file;
            }
        }
    }

    private static int ScanAssembly(string assemblyPath, ReaderParameters readerParams, ScanResult result)
    {
        var collected = 0;
        try
        {
            if (!PeUtils.HasManagedMetadata(assemblyPath))
            {
                return 0;
            }

            using var assembly = AssemblyDefinition.ReadAssembly(assemblyPath, readerParams);
            foreach (var module in assembly.Modules)
            {
                if (!module.AssemblyReferences.Any(r => HarmonyAssemblyNames.Contains(r.Name)))
                {
                    continue;
                }
                foreach (var type in module.Types)
                {
                    collected += ScanTypeRecursive(type, result);
                }
            }
        }
        catch (Exception e)
        {
            Logger.Main.Log($"CoreClrNoInlining: Failed to scan metadata in {assemblyPath}: {e.Message}");
        }
        return collected;
    }

    private static int ScanTypeRecursive(TypeDefinition type, ScanResult result)
    {
        var collected = 0;
        var classSpec = new PatchTargetSpec();
        var hasClassSpec = ExtractSpec(type.CustomAttributes, ref classSpec);

        var anyMethodHasOwnSpec = false;
        foreach (var method in type.Methods)
        {
            var methodSpec = classSpec;
            if (ExtractSpec(method.CustomAttributes, ref methodSpec))
            {
                anyMethodHasOwnSpec = true;
                if (RegisterSpec(result, methodSpec))
                {
                    collected++;
                }
            }
        }

        if (hasClassSpec && (classSpec.IsPatchAll || !anyMethodHasOwnSpec || HasConcreteTarget(classSpec)))
        {
            if (RegisterSpec(result, classSpec))
            {
                collected++;
            }
        }

        foreach (var nested in type.NestedTypes)
        {
            collected += ScanTypeRecursive(nested, result);
        }

        return collected;
    }

    private static bool RegisterSpec(ScanResult result, in PatchTargetSpec spec)
    {
        if (spec.DeclaringType == null && string.IsNullOrEmpty(spec.DeclaringTypeName))
        {
            return false;
        }

        var assemblyName = spec.DeclaringType?.AssemblyName;
        if (!string.IsNullOrEmpty(assemblyName))
        {
            if (!result.SpecsByAssembly.TryGetValue(assemblyName, out var list))
            {
                list = [];
                result.SpecsByAssembly[assemblyName] = list;
            }
            list.Add(spec);
        }
        else
        {
            result.UnscopedSpecs.Add(spec);
        }
        return true;
    }

    private static bool HasConcreteTarget(in PatchTargetSpec spec)
    {
        return !string.IsNullOrEmpty(spec.MethodName)
            || (spec.MethodType.HasValue && spec.MethodType.Value != MethodType.Normal)
            || spec.ArgumentTypes != null;
    }

    private static bool ExtractSpec(IList<CustomAttribute> attributes, ref PatchTargetSpec spec)
    {
        var found = false;
        foreach (var attr in attributes)
        {
            var attrName = attr.AttributeType?.Name;
            if (attrName == "HarmonyPatchAll")
            {
                spec.IsPatchAll = true;
                found = true;
            }
            else if (attrName == "HarmonyPatch")
            {
                found = true;
                ParseHarmonyPatchAttribute(attr, ref spec);
            }
        }
        return found;
    }

    private static void ParseHarmonyPatchAttribute(CustomAttribute attr, ref PatchTargetSpec spec)
    {
        string firstString = null;
        var stringCount = 0;

        foreach (var arg in attr.ConstructorArguments)
        {
            switch (arg.Type?.FullName)
            {
                case "System.Type" when arg.Value is TypeReference tr:
                    spec.DeclaringType = CaptureTypeSpec(tr);
                    spec.DeclaringTypeName = null;
                    break;
                case "System.String" when arg.Value is string s:
                    if (++stringCount == 1)
                    {
                        firstString = s;
                    }
                    else if (stringCount == 2)
                    {
                        spec.DeclaringTypeName = firstString;
                        spec.DeclaringType = null;
                        spec.MethodName = s;
                    }
                    break;
                case "System.Type[]":
                    spec.ArgumentTypes = ReadTypeSpecArray(arg.Value);
                    break;
                case "HarmonyLib.MethodType" or "Harmony.MethodType" when arg.Value is int mt:
                    spec.MethodType = (MethodType)mt;
                    break;
                case "HarmonyLib.ArgumentType[]" or "Harmony.ArgumentType[]":
                    spec.ArgumentVariations = ReadIntEnumArray<ArgumentType>(arg.Value);
                    break;
            }
        }

        if (stringCount == 1)
        {
            spec.MethodName = firstString;
        }

        if (!attr.HasProperties)
        {
            return;
        }

        foreach (var prop in attr.Properties)
        {
            switch (prop.Name)
            {
                case "declaringType" when prop.Argument.Value is TypeReference tr:
                    spec.DeclaringType = CaptureTypeSpec(tr);
                    spec.DeclaringTypeName = null;
                    break;
                case "methodName" when prop.Argument.Value is string mn:
                    spec.MethodName = mn;
                    break;
                case "methodType" when prop.Argument.Value is int mt:
                    spec.MethodType = (MethodType)mt;
                    break;
                case "argumentTypes":
                    spec.ArgumentTypes = ReadTypeSpecArray(prop.Argument.Value);
                    break;
            }
        }
    }

    private static TypeSpec CaptureTypeSpec(TypeReference typeRef)
    {
        switch (typeRef)
        {
            case null:
                return null;
            case ByReferenceType byRef:
                return new TypeSpec { IsByRef = true, Element = CaptureTypeSpec(byRef.ElementType) };
            case PointerType ptr:
                return new TypeSpec { IsPointer = true, Element = CaptureTypeSpec(ptr.ElementType) };
            case ArrayType arr:
                return new TypeSpec { ArrayRank = arr.Rank, Element = CaptureTypeSpec(arr.ElementType) };
            case GenericInstanceType git:
                var args = new TypeSpec[git.GenericArguments.Count];
                for (var i = 0; i < args.Length; i++)
                {
                    args[i] = CaptureTypeSpec(git.GenericArguments[i]);
                }
                var open = CaptureTypeSpec(git.ElementType);
                return new TypeSpec { Element = open, GenericArgs = args, AssemblyName = open?.AssemblyName };
            default:
                return new TypeSpec
                {
                    FullName = typeRef.FullName.Replace('/', '+'),
                    AssemblyName = typeRef.Scope switch
                    {
                        AssemblyNameReference assemblyReference => assemblyReference.Name,
                        ModuleDefinition module => module.Assembly?.Name?.Name,
                        _ => null
                    }
                };
        }
    }

    private static TypeSpec[] ReadTypeSpecArray(object value)
    {
        if (value is not CustomAttributeArgument[] arr)
        {
            return null;
        }

        var result = new TypeSpec[arr.Length];
        for (var i = 0; i < arr.Length; i++)
        {
            result[i] = CaptureTypeSpec(arr[i].Value as TypeReference);
        }
        return result;
    }

    private static T[] ReadIntEnumArray<T>(object value) where T : struct, Enum
    {
        if (value is not CustomAttributeArgument[] arr)
        {
            return null;
        }

        var result = new T[arr.Length];
        for (var i = 0; i < arr.Length; i++)
        {
            if (arr[i].Value is int raw)
            {
                result[i] = (T)Enum.ToObject(typeof(T), raw);
            }
        }
        return result;
    }
}
