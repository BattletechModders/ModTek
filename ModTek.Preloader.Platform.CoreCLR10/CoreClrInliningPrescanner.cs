using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using ModTek.Common;
using ModTek.Common.Globals;
using ModTek.Preloader.AssemblyResolution;
using Mono.Cecil;
using MonoMod.Core.Platforms;

namespace ModTek.Preloader;

// Scans ModTek.dll and mod DLLs under Mods/ metadata-only during CoreCLR preloading,
// then calls MonoMod's PlatformTriple.TryDisableInlining on declarative [HarmonyPatch] targets
// as soon as their declaring assemblies load (before RyuJIT can inline them).
internal static class CoreClrInliningPrescanner
{
    private const BindingFlags DeclaredAll = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
    // keep in sync with ModTek.Preloader.HarmonyShimmer/Shimmer.cs
    private static readonly string[] HarmonyAssemblyNames = ["0Harmony109", "0Harmony12", "0Harmony"];
    private static readonly Dictionary<string, List<PatchTargetSpec>> SpecsByAssembly = new(StringComparer.OrdinalIgnoreCase);
    private static readonly List<PatchTargetSpec> UnscopedSpecs = new();
    private static readonly HashSet<string> AppliedAssemblies = new(StringComparer.OrdinalIgnoreCase);

    private sealed class TypeSpec
    {
        internal string FullName;
        internal string AssemblyName;
        internal int ArrayRank; // 0 = not array, >0 = array rank
        internal bool IsByRef;
        internal bool IsPointer;
        internal TypeSpec Element;
        internal TypeSpec[] GenericArgs;
    }

    private struct PatchTargetSpec
    {
        internal TypeSpec DeclaringType;
        internal string DeclaringTypeName;
        internal string MethodName;
        internal MethodType? MethodType;
        internal TypeSpec[] ArgumentTypes;
        internal ArgumentType[] ArgumentVariations;
        internal bool IsPatchAll;
    }

    internal static void Setup()
    {
        var sw = Stopwatch.StartNew();
        var scannedAssemblies = 0;
        var specCount = 0;

        using (var resolver = AssemblyResolver.CreateReadOnlyMonoCecilResolver())
        {
            var readerParams = new ReaderParameters { ReadingMode = ReadingMode.Deferred, AssemblyResolver = resolver };
            foreach (var dllPath in EnumerateModAssemblies())
            {
                scannedAssemblies++;
                specCount += ScanAssembly(dllPath, readerParams);
            }
        }

        sw.Stop();
        Logger.Main.Log($"CoreClrInliningPrescanner: Scanned {scannedAssemblies} assemblies and collected {specCount} declarative [HarmonyPatch] spec(s) in {sw.ElapsedMilliseconds} ms.");

        if (specCount == 0)
        {
            return;
        }

        AppDomain.CurrentDomain.AssemblyLoad += (_, args) => ApplyToAssembly(args.LoadedAssembly);
        foreach (var loaded in AppDomain.CurrentDomain.GetAssemblies())
        {
            ApplyToAssembly(loaded);
        }
    }

    private static IEnumerable<string> EnumerateModAssemblies()
    {
        if (!Directory.Exists(Paths.ModsDirectory))
        {
            yield break;
        }

        var skipDotModTek = Paths.DotModTekDirectory + Path.DirectorySeparatorChar;
        foreach (var file in Directory.GetFiles(Paths.ModsDirectory, "*.dll", SearchOption.AllDirectories))
        {
            if (file.StartsWith(skipDotModTek, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            yield return file;
        }
    }

    private static int ScanAssembly(string assemblyPath, ReaderParameters readerParams)
    {
        var collected = 0;
        try
        {
            using var assembly = AssemblyDefinition.ReadAssembly(assemblyPath, readerParams);
            foreach (var module in assembly.Modules)
            {
                if (!module.AssemblyReferences.Any(r => HarmonyAssemblyNames.Contains(r.Name)))
                {
                    continue;
                }
                foreach (var type in module.Types)
                {
                    collected += ScanTypeRecursive(type);
                }
            }
        }
        catch (Exception e)
        {
            Logger.Main.Log($"CoreClrInliningPrescanner: Failed to scan metadata in {assemblyPath}: {e.Message}");
        }
        return collected;
    }

    private static int ScanTypeRecursive(TypeDefinition type)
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
                if (RegisterSpec(methodSpec))
                {
                    collected++;
                }
            }
        }

        if (hasClassSpec && (classSpec.IsPatchAll || !anyMethodHasOwnSpec || HasConcreteTarget(classSpec)))
        {
            if (RegisterSpec(classSpec))
            {
                collected++;
            }
        }

        foreach (var nested in type.NestedTypes)
        {
            collected += ScanTypeRecursive(nested);
        }

        return collected;
    }

    private static bool RegisterSpec(in PatchTargetSpec spec)
    {
        if (spec.DeclaringType == null && string.IsNullOrEmpty(spec.DeclaringTypeName))
        {
            return false;
        }

        var assemblyName = spec.DeclaringType?.AssemblyName;
        if (!string.IsNullOrEmpty(assemblyName))
        {
            if (!SpecsByAssembly.TryGetValue(assemblyName, out var list))
            {
                list = [];
                SpecsByAssembly[assemblyName] = list;
            }
            list.Add(spec);
        }
        else
        {
            UnscopedSpecs.Add(spec);
        }
        return true;
    }

    private static void ApplyToAssembly(Assembly assembly)
    {
        if (assembly == null || assembly.IsDynamic)
        {
            return;
        }

        var asmName = assembly.GetName().Name;
        if (string.IsNullOrEmpty(asmName) || !AppliedAssemblies.Add(asmName))
        {
            return;
        }

        var marked = 0;
        if (SpecsByAssembly.TryGetValue(asmName, out var scoped))
        {
            foreach (var spec in scoped)
            {
                marked += MarkTargetsForSpec(spec, assembly);
            }
            SpecsByAssembly.Remove(asmName);
        }

        if (UnscopedSpecs.Count > 0)
        {
            for (var i = UnscopedSpecs.Count - 1; i >= 0; i--)
            {
                var spec = UnscopedSpecs[i];
                var targetType = assembly.GetType(spec.DeclaringTypeName, throwOnError: false);
                if (targetType == null)
                {
                    continue;
                }
                marked += MarkTargetsForResolvedType(targetType, spec);
                UnscopedSpecs.RemoveAt(i);
            }
        }

        if (marked > 0)
        {
            Logger.Main.Log($"CoreClrInliningPrescanner: Pre-marked {marked} target(s) in {asmName}.");
        }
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

    private static int MarkTargetsForSpec(in PatchTargetSpec spec, Assembly hintAssembly)
    {
        var targetType = ResolveTypeSpec(spec.DeclaringType, hintAssembly);
        return targetType == null ? 0 : MarkTargetsForResolvedType(targetType, spec);
    }

    private static int MarkTargetsForResolvedType(Type targetType, in PatchTargetSpec spec)
    {
        Type[] argTypes = null;
        if (spec.ArgumentTypes != null)
        {
            argTypes = new Type[spec.ArgumentTypes.Length];
            for (var i = 0; i < spec.ArgumentTypes.Length; i++)
            {
                var resolvedArg = ResolveTypeSpec(spec.ArgumentTypes[i], hintAssembly: null);
                if (resolvedArg == null)
                {
                    return 0;
                }

                if (spec.ArgumentVariations != null && i < spec.ArgumentVariations.Length)
                {
                    resolvedArg = spec.ArgumentVariations[i] switch
                    {
                        ArgumentType.Ref or ArgumentType.Out => resolvedArg.MakeByRefType(),
                        ArgumentType.Pointer => resolvedArg.MakePointerType(),
                        _ => resolvedArg
                    };
                }
                argTypes[i] = resolvedArg;
            }
        }

        var marked = 0;
        foreach (var target in ResolveTargetMethods(targetType, spec, argTypes))
        {
            if (target == null
                || target.IsAbstract
                || target.IsGenericMethodDefinition
                || target.DeclaringType?.IsGenericTypeDefinition == true
                || !CoreClrInliningState.PreMarkedMethods.Add(target))
            {
                continue;
            }

            try
            {
                if (PlatformTriple.Current.TryDisableInlining(target))
                {
                    marked++;
                }
            }
            catch (Exception e)
            {
                Logger.Main.Log($"CoreClrInliningPrescanner: TryDisableInlining failed for {target.DeclaringType?.FullName}.{target.Name}: {e.Message}");
            }
        }
        return marked;
    }

    private static IEnumerable<MethodBase> ResolveTargetMethods(Type targetType, in PatchTargetSpec spec, Type[] argTypes)
    {
        var results = new List<MethodBase>();
        if (spec.IsPatchAll)
        {
            results.AddRange(targetType.GetMethods(DeclaredAll));
            results.AddRange(targetType.GetConstructors(DeclaredAll));
            return results;
        }

        var methodType = spec.MethodType ?? MethodType.Normal;
        var methodName = spec.MethodName;
        try
        {
            switch (methodType)
            {
                case MethodType.Normal when !string.IsNullOrEmpty(methodName):
                    if (argTypes != null)
                    {
                        AddIfNotNull(results, AccessTools.Method(targetType, methodName, argTypes));
                    }
                    else
                    {
                        foreach (var m in targetType.GetMethods(AccessTools.all))
                        {
                            if (m.Name == methodName)
                            {
                                results.Add(m);
                            }
                        }
                    }
                    break;

                case MethodType.Getter or MethodType.Setter:
                    AddIfNotNull(results, ResolvePropertyAccessor(targetType, methodName, argTypes, isGetter: methodType == MethodType.Getter));
                    break;

                case MethodType.Constructor:
                    if (argTypes != null)
                    {
                        AddIfNotNull(results, AccessTools.Constructor(targetType, argTypes));
                    }
                    else
                    {
                        results.AddRange(targetType.GetConstructors(DeclaredAll));
                    }
                    break;

                case MethodType.StaticConstructor:
                    AddIfNotNull(results, targetType.TypeInitializer);
                    break;

                case MethodType.Enumerator or MethodType.Async when !string.IsNullOrEmpty(methodName):
                    var outer = argTypes != null
                        ? AccessTools.Method(targetType, methodName, argTypes)
                        : targetType.GetMethods(AccessTools.all).FirstOrDefault(m => m.Name == methodName);
                    if (outer != null)
                    {
                        AddIfNotNull(results, methodType == MethodType.Enumerator ? AccessTools.EnumeratorMoveNext(outer) : AccessTools.AsyncMoveNext(outer));
                    }
                    break;
            }
        }
        catch
        {
            // Ignore unresolvable targets during prescan; runtime Harmony reports actual diagnostics.
        }

        return results;
    }

    private static MethodBase ResolvePropertyAccessor(Type targetType, string propertyName, Type[] argTypes, bool isGetter)
    {
        if (!string.IsNullOrEmpty(propertyName))
        {
            var prop = AccessTools.Property(targetType, propertyName);
            return isGetter ? prop?.GetGetMethod(true) : prop?.GetSetMethod(true);
        }
        return AccessTools.Method(targetType, isGetter ? "get_Item" : "set_Item", argTypes);
    }

    private static void AddIfNotNull(List<MethodBase> list, MethodBase method)
    {
        if (method != null)
        {
            list.Add(method);
        }
    }

    private static Type ResolveTypeSpec(TypeSpec spec, Assembly hintAssembly)
    {
        if (spec == null)
        {
            return null;
        }
        if (spec.IsByRef)
        {
            return ResolveTypeSpec(spec.Element, hintAssembly)?.MakeByRefType();
        }
        if (spec.IsPointer)
        {
            return ResolveTypeSpec(spec.Element, hintAssembly)?.MakePointerType();
        }
        if (spec.ArrayRank > 0)
        {
            var elem = ResolveTypeSpec(spec.Element, hintAssembly);
            return elem == null ? null : (spec.ArrayRank == 1 ? elem.MakeArrayType() : elem.MakeArrayType(spec.ArrayRank));
        }
        if (spec.GenericArgs != null)
        {
            var open = ResolveTypeSpec(spec.Element, hintAssembly);
            if (open == null || !open.IsGenericTypeDefinition)
            {
                return null;
            }
            var args = new Type[spec.GenericArgs.Length];
            for (var i = 0; i < args.Length; i++)
            {
                args[i] = ResolveTypeSpec(spec.GenericArgs[i], hintAssembly: null);
                if (args[i] == null)
                {
                    return null;
                }
            }
            return open.MakeGenericType(args);
        }

        if (hintAssembly != null)
        {
            var fromHint = hintAssembly.GetType(spec.FullName, throwOnError: false);
            if (fromHint != null)
            {
                return fromHint;
            }
        }

        if (!string.IsNullOrEmpty(spec.AssemblyName))
        {
            var qualified = Type.GetType($"{spec.FullName}, {spec.AssemblyName}", throwOnError: false);
            if (qualified != null)
            {
                return qualified;
            }
        }

        return AccessTools.TypeByName(spec.FullName);
    }
}
