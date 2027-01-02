using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using ModTek.Common;
using MonoMod.Core.Platforms;
using PatchTargetSpec = ModTek.Preloader.CoreClrNoInliningHarmonyAttributeScanner.PatchTargetSpec;
using TypeSpec = ModTek.Preloader.CoreClrNoInliningHarmonyAttributeScanner.TypeSpec;

namespace ModTek.Preloader;

// Hooks AssemblyLoad and calls MonoMod's PlatformTriple.TryDisableInlining on declarative [HarmonyPatch]
// targets as soon as their declaring assemblies load (before RyuJIT can inline them).
internal static class CoreClrNoInliningHarmonyAttributeMarker
{
    private const BindingFlags DeclaredAll = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
    // AssemblyLoad fires on whichever thread loads an assembly. Held only to read or change the collections, never while
    // resolving types: that can load assemblies, and another loading thread could be waiting for this lock.
    private static readonly object SpecsLock = new();
    private static readonly Dictionary<string, List<PatchTargetSpec>> SpecsByAssembly = new(StringComparer.OrdinalIgnoreCase);
    private static readonly List<PatchTargetSpec> UnscopedSpecs = new();
    private static readonly HashSet<string> AppliedAssemblies = new(StringComparer.OrdinalIgnoreCase);

    internal static void Setup()
    {
        var sw = Stopwatch.StartNew();
        var result = CoreClrNoInliningHarmonyAttributeScanner.Scan();
        sw.Stop();

        Logger.Main.Log($"CoreClrNoInlining: Scanned {result.ScannedAssemblies} assemblies and collected {result.SpecCount} declarative [HarmonyPatch] spec(s) in {sw.ElapsedMilliseconds} ms.");

        if (result.SpecCount == 0)
        {
            return;
        }

        foreach (var entry in result.SpecsByAssembly)
        {
            SpecsByAssembly.Add(entry.Key, entry.Value);
        }
        UnscopedSpecs.AddRange(result.UnscopedSpecs);

        AppDomain.CurrentDomain.AssemblyLoad += (_, args) => ApplyToAssembly(args.LoadedAssembly);
        foreach (var loaded in AppDomain.CurrentDomain.GetAssemblies())
        {
            ApplyToAssembly(loaded);
        }
    }

    private static void ApplyToAssembly(Assembly assembly)
    {
        if (assembly == null || assembly.IsDynamic)
        {
            return;
        }

        var asmName = assembly.GetName().Name;
        if (string.IsNullOrEmpty(asmName))
        {
            return;
        }

        List<PatchTargetSpec> scoped;
        PatchTargetSpec[] unscoped;
        lock (SpecsLock)
        {
            if (!AppliedAssemblies.Add(asmName))
            {
                return;
            }
            SpecsByAssembly.Remove(asmName, out scoped);
            unscoped = UnscopedSpecs.ToArray();
        }

        var marked = 0;
        if (scoped != null)
        {
            foreach (var spec in scoped)
            {
                marked += MarkTargetsForSpec(spec, assembly);
            }
        }

        foreach (var spec in unscoped)
        {
            var targetType = assembly.GetType(spec.DeclaringTypeName, throwOnError: false);
            if (targetType == null)
            {
                continue;
            }
            marked += MarkTargetsForResolvedType(targetType, spec);
            lock (SpecsLock)
            {
                UnscopedSpecs.Remove(spec);
            }
        }

        if (marked > 0)
        {
            Logger.Main.Log($"CoreClrNoInlining: Pre-marked {marked} target(s) in {asmName}.");
        }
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
            if (!CoreClrNoInliningState.TryMark(target))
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
                Logger.Main.Log($"CoreClrNoInlining: TryDisableInlining failed for {target.DeclaringType?.FullName}.{target.Name}: {e.Message}");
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
