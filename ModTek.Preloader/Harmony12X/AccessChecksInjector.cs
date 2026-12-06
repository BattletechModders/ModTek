using System;
using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;
using ModTek.Preloader.Loader;

namespace ModTek.Preloader.Harmony12X;

// Mono skips member access checks for code built against a publicized Assembly-CSharp; CoreCLR enforces them and
// throws MethodAccessException / FieldAccessException / TypeAccessException at the mod's first non-public access.
// CoreCLR honours [assembly: IgnoresAccessChecksTo("<name>")], matched by the attribute's full name in whichever
// assembly defines it, so the shim step defines that attribute inside the mod assembly (as Krafs.Publicizer's
// IgnoresAccessChecksTo strategy does) and names every non-BCL assembly the mod references: game, ModTek and other
// mods alike. The game assembly itself is left untouched.
internal static class AccessChecksInjector
{
    private const string AttributeNamespace = "System.Runtime.CompilerServices";
    private const string AttributeName = "IgnoresAccessChecksToAttribute";

    internal static bool AddIgnoresAccessChecksTo(AssemblyDefinition assembly)
    {
        var module = assembly.MainModule;
        var granted = new HashSet<string>(
            assembly.CustomAttributes
                .Where(IsIgnoresAccessChecksTo)
                .Select(a => a.ConstructorArguments.Count == 1 ? a.ConstructorArguments[0].Value as string : null)
                .Where(n => n != null),
            StringComparer.Ordinal
        );
        var targets = module.AssemblyReferences
            .Select(r => r.Name)
            .Where(n => !IsRuntimeAssembly(n) && !granted.Contains(n))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (targets.Count == 0)
        {
            return false;
        }

        var ctor = GetOrDefineAttributeConstructor(module);
        if (ctor == null)
        {
            Logger.Main.Log($"Assembly {assembly.Name.Name} defines {AttributeNamespace}.{AttributeName} without a (string) constructor; access checks left as they are.");
            return false;
        }

        foreach (var target in targets)
        {
            var attribute = new CustomAttribute(ctor);
            attribute.ConstructorArguments.Add(new CustomAttributeArgument(module.TypeSystem.String, target));
            assembly.CustomAttributes.Add(attribute);
        }
        Logger.Main.Log($"Assembly {assembly.Name.Name} ignores access checks to {string.Join(", ", targets)}.");
        return true;
    }

    private static bool IsIgnoresAccessChecksTo(CustomAttribute attribute)
    {
        var type = attribute.AttributeType;
        return type.Name == AttributeName && type.Namespace == AttributeNamespace;
    }

    // The runtime's own assemblies: nothing a mod was built to reach into, and never publicized.
    private static bool IsRuntimeAssembly(string name)
    {
        return name == "mscorlib"
            || name == "netstandard"
            || name == "System"
            || name.StartsWith("System.", StringComparison.Ordinal)
            || name.StartsWith("Microsoft.", StringComparison.Ordinal);
    }

    // A mod built with Krafs.Publicizer's IgnoresAccessChecksTo strategy already defines the type: reuse it. Otherwise
    // define an internal one deriving from the mod's own core library's System.Attribute. CoreCLR reads only the
    // constructor argument, so the type carries no AttributeUsage (reflection does not enforce AllowMultiple on
    // assembly attributes read without inheritance).
    private static MethodReference GetOrDefineAttributeConstructor(ModuleDefinition module)
    {
        var existing = module.GetType(AttributeNamespace, AttributeName);
        if (existing != null)
        {
            return existing.Methods.FirstOrDefault(m =>
                m.IsConstructor && !m.IsStatic && m.Parameters.Count == 1 && m.Parameters[0].ParameterType.MetadataType == MetadataType.String
            );
        }

        var attributeBase = new TypeReference("System", "Attribute", module, module.TypeSystem.CoreLibrary);
        var type = new TypeDefinition(
            AttributeNamespace,
            AttributeName,
            TypeAttributes.Class | TypeAttributes.NotPublic | TypeAttributes.Sealed | TypeAttributes.BeforeFieldInit,
            attributeBase
        );

        var ctor = new MethodDefinition(
            ".ctor",
            MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.SpecialName | MethodAttributes.RTSpecialName,
            module.TypeSystem.Void
        );
        ctor.Parameters.Add(new ParameterDefinition("assemblyName", ParameterAttributes.None, module.TypeSystem.String));
        var baseCtor = new MethodReference(".ctor", module.TypeSystem.Void, attributeBase) { HasThis = true };
        var il = ctor.Body.GetILProcessor();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Call, baseCtor);
        il.Emit(OpCodes.Ret);

        type.Methods.Add(ctor);
        module.Types.Add(type);
        return ctor;
    }
}
