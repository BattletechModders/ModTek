using System;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace ModTek.Preloader.Platform.CoreCLR10.CompatShimmer;

internal static class DefineDynamicAssemblyRewriter
{
    // Mods built for Mono (BTSimpleMechAssembly, BTMechDumper, BTX_CAC_Compatibility, through their embedded
    // AccessExtensionPatcher) call AppDomain.DefineDynamicAssembly(AssemblyName, AssemblyBuilderAccess) at startup to
    // generate types that implement internal interfaces of the mod's assembly.
    //
    // On Mono that worked because:
    //  - Mono's mscorlib has the instance AppDomain.DefineDynamicAssembly overload.
    //  - Mono skips visibility checks, so the generated assembly could implement the mod's internal interfaces.
    //
    // A mod built for CoreCLR would instead:
    //  - call the static AssemblyBuilder.DefineDynamicAssembly, the only form .NET Core/.NET 10 has;
    //  - grant the new dynamic assembly access to the mod's internals by stamping the builder with
    //    IgnoresAccessChecksTo("<this mod>") through SetCustomAttribute before defining types. The grant is per
    //    accessing assembly, and the dynamic assembly inherits nothing from the mod.
    //
    // This rewriter bridges both without recompiling: it injects a shim into the mod module that takes and ignores the
    // AppDomain, forwards to the static method, and emits the same SetCustomAttribute call on the returned builder.
    internal static bool Patch(AssemblyDefinition assembly)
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

    // Injected into the mod module: drops the AppDomain, forwards to the static AssemblyBuilder.DefineDynamicAssembly, and
    // stamps the returned builder with IgnoresAccessChecksTo for this mod's assembly.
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

    // IgnoresAccessChecksTo is matched by name by the runtime; the dynamic assembly needs its own grant because visibility
    // checks are per accessing assembly and it inherits none from the mod.
    private static void EmitIgnoresAccessChecksTo(ILProcessor il, ModuleDefinition module, MethodReference original, MethodReference attributeCtor)
    {
        EmitSetCustomAttribute(il, module, original, attributeCtor, module.Assembly.Name.Name);
    }

    // Emits what a CoreCLR-native mod would write in source, with the AssemblyBuilder on the stack and left there:
    // builder.SetCustomAttribute(new CustomAttributeBuilder(<attributeCtor>, new object[] { <constructorArguments> }));
    private static void EmitSetCustomAttribute(ILProcessor il, ModuleDefinition module, MethodReference original, MethodReference attributeCtor, params string[] constructorArguments)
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
        il.Emit(OpCodes.Ldc_I4, constructorArguments.Length);
        il.Emit(OpCodes.Newarr, module.TypeSystem.Object);
        for (var i = 0; i < constructorArguments.Length; i++)
        {
            il.Emit(OpCodes.Dup);
            il.Emit(OpCodes.Ldc_I4, i);
            il.Emit(OpCodes.Ldstr, constructorArguments[i]);
            il.Emit(OpCodes.Stelem_Ref);
        }
        il.Emit(OpCodes.Newobj, newAttribute);
        il.Emit(OpCodes.Callvirt, setAttribute);
    }
}
