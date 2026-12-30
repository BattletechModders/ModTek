using System;
using System.IO;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace ModTek.Preloader.Platform.CoreCLR10.CompatShimmer;

// Unity 6/7 changed UnityEngine.CoreModule in two ways that break mods built against Unity 2018:
//  1. UnityEngine.Input moved to UnityEngine.InputLegacyModule with no type forwarder left behind, so any mod method that
//     touches Input throws TypeLoadException when it is compiled. The rewrite adds the forwarder.
//  2. Block-compressed textures (DXT1/5, BC4/5/7, crunched) must have sizes divisible by 4. Unity 2018 accepted any size,
//     and mods create e.g. a 2x2 DXT5 texture before LoadImage. The rewrite demotes such textures to RGBA32 (BC6H is HDR and
//     is left alone).
internal static class UnityCoreModuleRewriter
{
    internal const string AssemblyName = "UnityEngine.CoreModule";
    private const string InputLegacyAssemblyFileName = "UnityEngine.InputLegacyModule.dll";
    private const string BlockSafeFormat = "PortBlockSafeFormat";

    // TextureFormat values stored in 4x4 blocks: DXT1, DXT5, BC4, BC5, BC7, DXT1Crunched, DXT5Crunched.
    private static readonly int[] BlockFormats = [10, 12, 26, 27, 25, 28, 29];

    internal static bool Patch(AssemblyDefinition assembly)
    {
        try
        {
            var module = assembly.MainModule;
            var target = ReadInputLegacyAssemblyName(assembly);
            if (target == null)
            {
                Console.WriteLine($"CoreModule rewrite skipped: no {InputLegacyAssemblyFileName} found for `{assembly.Name.Name}`.");
                return false;
            }

            var forwarded = ForwardInput(module, target);
            var textures = AllowAnyCompressedSize(module);
            return forwarded || textures;
        }
        catch (Exception e)
        {
            Console.WriteLine($"CoreModule rewrite failed: {e}");
            return false;
        }
    }

    private static AssemblyNameReference ReadInputLegacyAssemblyName(AssemblyDefinition assembly)
    {
        var corePath = assembly.MainModule.FileName;
        var legacyPath = string.IsNullOrEmpty(corePath)
            ? null
            : Path.Combine(Path.GetDirectoryName(corePath), InputLegacyAssemblyFileName);
        if (legacyPath == null || !File.Exists(legacyPath))
        {
            legacyPath = null;
            if (assembly.MainModule.AssemblyResolver is DefaultAssemblyResolver resolver)
            {
                foreach (var directory in resolver.GetSearchDirectories())
                {
                    var candidate = Path.Combine(directory, InputLegacyAssemblyFileName);
                    if (File.Exists(candidate))
                    {
                        legacyPath = candidate;
                        break;
                    }
                }
            }
        }

        if (legacyPath == null)
        {
            return null;
        }

        using var legacy = AssemblyDefinition.ReadAssembly(legacyPath, new ReaderParameters { ReadingMode = ReadingMode.Deferred });
        return new AssemblyNameReference(legacy.Name.Name, legacy.Name.Version);
    }

    private static bool ForwardInput(ModuleDefinition module, AssemblyNameReference target)
    {
        foreach (var type in module.Types)
        {
            if (type.FullName == "UnityEngine.Input")
            {
                Console.WriteLine("\tUnityEngine.Input forwarder not needed: CoreModule defines Input.");
                return false;
            }
        }
        foreach (var type in module.ExportedTypes)
        {
            if (type.FullName == "UnityEngine.Input")
            {
                Console.WriteLine("\tUnityEngine.Input forwarder already present.");
                return false;
            }
        }
        module.AssemblyReferences.Add(target);
        module.ExportedTypes.Add(new ExportedType("UnityEngine", "Input", module, target) { Attributes = TypeAttributes.Forwarder });
        Console.WriteLine($"\tAdded type forwarder UnityEngine.Input -> {target.Name}.");
        return true;
    }

    private static bool AllowAnyCompressedSize(ModuleDefinition module)
    {
        var texture2D = module.GetType("UnityEngine.Texture2D");
        if (texture2D == null)
        {
            Console.WriteLine("\tTexture size fix skipped: no UnityEngine.Texture2D.");
            return false;
        }
        foreach (var method in texture2D.Methods)
        {
            if (method.Name == BlockSafeFormat)
            {
                Console.WriteLine("\tTexture size fix already present.");
                return false;
            }
        }

        // the one internal constructor (int width, int height, TextureFormat format, ...) that calls Texture's constructor
        MethodDefinition ctor = null;
        var found = 0;
        foreach (var method in texture2D.Methods)
        {
            if (!method.IsConstructor || method.IsStatic || !method.HasBody || method.Parameters.Count < 3)
            {
                continue;
            }
            if (method.Parameters[0].ParameterType.FullName != "System.Int32"
                || method.Parameters[1].ParameterType.FullName != "System.Int32"
                || method.Parameters[2].ParameterType.FullName != "UnityEngine.TextureFormat")
            {
                continue;
            }
            foreach (var instruction in method.Body.Instructions)
            {
                if (instruction.OpCode == OpCodes.Call
                    && instruction.Operand is MethodReference { Name: ".ctor" } callee
                    && callee.DeclaringType.FullName == "UnityEngine.Texture")
                {
                    ctor = method;
                    found++;
                    break;
                }
            }
        }
        if (found != 1)
        {
            Console.WriteLine($"\tTexture size fix skipped: found {found} matching Texture2D constructors, expected 1.");
            return false;
        }

        var format = ctor.Parameters[2].ParameterType;
        var helper = new MethodDefinition(BlockSafeFormat, MethodAttributes.Private | MethodAttributes.Static | MethodAttributes.HideBySig, format);
        helper.Parameters.Add(new ParameterDefinition("width", ParameterAttributes.None, module.TypeSystem.Int32));
        helper.Parameters.Add(new ParameterDefinition("height", ParameterAttributes.None, module.TypeSystem.Int32));
        helper.Parameters.Add(new ParameterDefinition("format", ParameterAttributes.None, format));
        var il = helper.Body.GetILProcessor();
        var keep = il.Create(OpCodes.Ldarg_2);
        var demote = il.Create(OpCodes.Ldc_I4_4); // RGBA32
        // if (((width | height) & 3) == 0) return format;
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldarg_1);
        il.Emit(OpCodes.Or);
        il.Emit(OpCodes.Ldc_I4_3);
        il.Emit(OpCodes.And);
        il.Emit(OpCodes.Brfalse, keep);
        foreach (var blockFormat in BlockFormats)
        {
            il.Emit(OpCodes.Ldarg_2);
            il.Emit(OpCodes.Ldc_I4, blockFormat);
            il.Emit(OpCodes.Beq, demote);
        }
        il.Append(keep);
        il.Emit(OpCodes.Ret);
        il.Append(demote);
        il.Emit(OpCodes.Ret);
        texture2D.Methods.Add(helper);

        // format = PortBlockSafeFormat(width, height, format); at the top of the constructor
        var body = ctor.Body.GetILProcessor();
        var first = ctor.Body.Instructions[0];
        body.InsertBefore(first, body.Create(OpCodes.Ldarg, ctor.Parameters[0]));
        body.InsertBefore(first, body.Create(OpCodes.Ldarg, ctor.Parameters[1]));
        body.InsertBefore(first, body.Create(OpCodes.Ldarg, ctor.Parameters[2]));
        body.InsertBefore(first, body.Create(OpCodes.Call, helper));
        body.InsertBefore(first, body.Create(OpCodes.Starg, ctor.Parameters[2]));
        Console.WriteLine($"\tAdded the block-compressed texture size fix to {ctor.FullName}.");
        return true;
    }
}
