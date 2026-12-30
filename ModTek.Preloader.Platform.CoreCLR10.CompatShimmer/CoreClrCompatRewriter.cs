using System;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace ModTek.Preloader.Platform.CoreCLR10.CompatShimmer;

// Mono accepts three things in a mod that CoreCLR rejects, the first two on load, the third when the method is compiled:
//  1. Pure-IL assemblies compiled for one CPU: PlatformTarget=x86 (CorFlags ILOnly | Required32Bit) fails on any 64-bit
//     CoreCLR, PlatformTarget=x64 fails on arm64 (Apple Silicon), both with FileLoadException ("assembly architecture is
//     not compatible"). An I386 header without Required32Bit is AnyCPU.
//  2. Obfuscators such as ConfuserEx 1.2.0 nest helper types under the global <Module> TypeDef: CoreCLR throws
//     BadImageFormatException ("Enclosing type(s) not found"). Promoting them to top-level types preserves their
//     methods, nested children, and metadata tokens while keeping <Module> valid on CoreCLR.
//  3. AppDomain.DefineDynamicAssembly(AssemblyName, AssemblyBuilderAccess) is .NET Framework only and throws
//     MissingMethodException. AssemblyBuilder has the same method as a static one. Mods that embed AccessExtensionPatcher
//     (BTSimpleMechAssembly, BTMechDumper, BTX_CAC_Compatibility) call the old one. The types they generate implement the
//     mod's internal interfaces, which Mono allows, so the new assembly also gets access to the mod's internals.
internal static class CoreClrCompatRewriter
{
    internal static bool Patch(AssemblyDefinition assembly)
    {
        var changed = MakeAnyCpu(assembly) | UnnestModuleTypes(assembly) | RetargetDefineDynamicAssembly(assembly);
        return changed;
    }

    private static bool MakeAnyCpu(AssemblyDefinition assembly)
    {
        var module = assembly.MainModule;
        // only pure IL can be retargeted, mixed-mode and ReadyToRun images carry native code for their CPU
        if ((module.Attributes & ModuleAttributes.ILOnly) == 0
            || (module.Architecture == TargetArchitecture.I386
                && (module.Attributes & ModuleAttributes.Required32Bit) == 0))
        {
            return false;
        }

        Console.WriteLine($"Assembly {assembly.Name.Name} retargeted from {module.Architecture} ({module.Attributes}) to AnyCPU.");
        module.Architecture = TargetArchitecture.I386;
        module.Attributes &= ~(ModuleAttributes.Required32Bit | ModuleAttributes.Preferred32Bit);
        return true;
    }

    private static bool UnnestModuleTypes(AssemblyDefinition assembly)
    {
        var module = assembly.MainModule;
        var moduleType = module.GetType("<Module>");
        if (moduleType == null || !moduleType.HasNestedTypes)
        {
            return false;
        }

        var nested = moduleType.NestedTypes.ToList();
        foreach (var type in nested)
        {
            moduleType.NestedTypes.Remove(type);
            var vis = type.Attributes & TypeAttributes.VisibilityMask;
            var newVis = vis == TypeAttributes.NestedPublic ? TypeAttributes.Public : TypeAttributes.NotPublic;
            type.Attributes = (type.Attributes & ~TypeAttributes.VisibilityMask) | newVis;
            module.Types.Add(type);
        }

        Console.WriteLine($"Assembly {assembly.Name.Name} promoted {nested.Count} type(s) nested under <Module> to top-level.");
        return true;
    }

    private static bool RetargetDefineDynamicAssembly(AssemblyDefinition assembly)
    {
        var module = assembly.MainModule;
        // most mods never call it: don't read their method bodies
        var original = module.GetMemberReferences().OfType<MethodReference>().FirstOrDefault(IsAppDomainDefineDynamicAssembly);
        if (original == null)
        {
            return false;
        }

        // The AppDomain is already on the stack below the arguments, so call a helper that takes and ignores it. That keeps
        // the call's size: Cecil does not widen short branches when a body grows.
        var helper = DefineDynamicAssemblyHelper(module, original);
        var count = 0;
        foreach (var method in module.GetTypes().SelectMany(t => t.Methods).Where(m => m.HasBody))
        {
            foreach (var instruction in method.Body.Instructions)
            {
                if ((instruction.OpCode == OpCodes.Callvirt || instruction.OpCode == OpCodes.Call)
                    && instruction.Operand is MethodReference callee && IsAppDomainDefineDynamicAssembly(callee))
                {
                    instruction.OpCode = OpCodes.Call;
                    instruction.Operand = helper;
                    count++;
                }
            }
        }

        if (count == 0)
        {
            return false;
        }

        module.Types.Add(helper.DeclaringType);
        Console.WriteLine($"Assembly {assembly.Name.Name} had {count} call(s) to AppDomain.DefineDynamicAssembly retargeted to AssemblyBuilder.");
        return true;
    }

    private static bool IsAppDomainDefineDynamicAssembly(MethodReference method)
    {
        return method.Name == "DefineDynamicAssembly"
            && method.DeclaringType.FullName == "System.AppDomain"
            && method.Parameters.Count == 2;
    }

    private static MethodDefinition DefineDynamicAssemblyHelper(ModuleDefinition module, MethodReference original)
    {
        var target = new MethodReference(original.Name, original.ReturnType, original.ReturnType);
        var helper = new MethodDefinition(
            original.Name,
            MethodAttributes.Assembly | MethodAttributes.Static | MethodAttributes.HideBySig,
            original.ReturnType
        );
        helper.Parameters.Add(new ParameterDefinition(original.DeclaringType));
        foreach (var parameter in original.Parameters)
        {
            target.Parameters.Add(new ParameterDefinition(parameter.ParameterType));
            helper.Parameters.Add(new ParameterDefinition(parameter.ParameterType));
        }

        var il = helper.Body.GetILProcessor();
        il.Emit(OpCodes.Ldarg_1);
        il.Emit(OpCodes.Ldarg_2);
        il.Emit(OpCodes.Call, target);
        var attributeCtor = AccessChecksRewriter.GetOrDefineAttributeConstructor(module);
        if (attributeCtor != null)
        {
            EmitIgnoresAccessChecksTo(il, module, original, attributeCtor);
        }
        il.Emit(OpCodes.Ret);

        var type = new TypeDefinition(
            "ModTek.Generated",
            "AppDomainCompat",
            TypeAttributes.NotPublic | TypeAttributes.Abstract | TypeAttributes.Sealed | TypeAttributes.BeforeFieldInit,
            module.TypeSystem.Object
        );
        type.Methods.Add(helper);
        return helper;
    }

    // With the AssemblyBuilder on the stack, and left there:
    // builder.SetCustomAttribute(new CustomAttributeBuilder(<the attribute's constructor>, new object[] { "<this mod>" }));
    private static void EmitIgnoresAccessChecksTo(ILProcessor il, ModuleDefinition module, MethodReference original, MethodReference attributeCtor)
    {
        var scope = original.DeclaringType.Scope;
        var attributeBuilder = new TypeReference("System.Reflection.Emit", "CustomAttributeBuilder", module, scope);
        var constructorInfo = new TypeReference("System.Reflection", "ConstructorInfo", module, scope);
        var methodBase = new TypeReference("System.Reflection", "MethodBase", module, scope);

        var getMethod = new MethodReference("GetMethodFromHandle", methodBase, methodBase);
        getMethod.Parameters.Add(new ParameterDefinition(new TypeReference("System", "RuntimeMethodHandle", module, scope, true)));
        var newAttribute = new MethodReference(".ctor", module.TypeSystem.Void, attributeBuilder) { HasThis = true };
        newAttribute.Parameters.Add(new ParameterDefinition(constructorInfo));
        newAttribute.Parameters.Add(new ParameterDefinition(new ArrayType(module.TypeSystem.Object)));
        var setAttribute = new MethodReference("SetCustomAttribute", module.TypeSystem.Void, original.ReturnType) { HasThis = true };
        setAttribute.Parameters.Add(new ParameterDefinition(attributeBuilder));

        il.Emit(OpCodes.Dup);
        il.Emit(OpCodes.Ldtoken, attributeCtor);
        il.Emit(OpCodes.Call, getMethod);
        il.Emit(OpCodes.Castclass, constructorInfo);
        il.Emit(OpCodes.Ldc_I4_1);
        il.Emit(OpCodes.Newarr, module.TypeSystem.Object);
        il.Emit(OpCodes.Dup);
        il.Emit(OpCodes.Ldc_I4_0);
        il.Emit(OpCodes.Ldstr, module.Assembly.Name.Name);
        il.Emit(OpCodes.Stelem_Ref);
        il.Emit(OpCodes.Newobj, newAttribute);
        il.Emit(OpCodes.Callvirt, setAttribute);
    }
}
