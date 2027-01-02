using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib.Public.Patching;

namespace ModTek.Features.CoreClrNoInlining;

// Walks raw CIL bytes directly to extract call/callvirt/newobj targets without allocating a DynamicMethodDefinition
// and full instruction graph per patched method (~15 ms / 5 MB vs ~490 ms / 200 MB across BTA's ~2,200 targets).
internal static class FastDirectCallReader
{
    private const sbyte InvalidOpcode = -1;
    private const sbyte SwitchOpcode = -2;
    private static readonly sbyte[] s_oneByteOperandSizes = new sbyte[256];
    private static readonly sbyte[] s_twoByteOperandSizes = new sbyte[256];

    static FastDirectCallReader()
    {
        for (var i = 0; i < 256; i++)
        {
            s_oneByteOperandSizes[i] = InvalidOpcode;
            s_twoByteOperandSizes[i] = InvalidOpcode;
        }

        foreach (var field in typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static))
        {
            if (field.FieldType != typeof(OpCode))
            {
                continue;
            }

            var op = (OpCode)field.GetValue(null);
            if (op.OpCodeType == OpCodeType.Nternal)
            {
                continue;
            }

            var size = GetOperandSize(op.OperandType);
            var val = (ushort)op.Value;
            if (op.Size == 1)
            {
                s_oneByteOperandSizes[val & 0xFF] = size;
            }
            else if (op.Size == 2 && (val >> 8) == 0xFE)
            {
                s_twoByteOperandSizes[val & 0xFF] = size;
            }
        }
    }

    private static sbyte GetOperandSize(OperandType operandType)
    {
        return operandType switch
        {
            OperandType.InlineNone => 0,
            OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
            OperandType.InlineVar => 2,
            OperandType.InlineBrTarget or OperandType.InlineField or OperandType.InlineI
                or OperandType.InlineMethod or OperandType.InlineSig or OperandType.InlineString
                or OperandType.InlineTok or OperandType.InlineType or OperandType.ShortInlineR => 4,
            OperandType.InlineI8 or OperandType.InlineR => 8,
            OperandType.InlineSwitch => SwitchOpcode,
            _ => InvalidOpcode
        };
    }

    private static bool CanRead(MethodBase original)
    {
        return
            // A missing method has no IL to scan.
            original != null
            // Generic methods need concrete type arguments to resolve IL tokens.
            && !original.IsGenericMethod
            // Methods on generic type definitions need a concrete instantiation to resolve type tokens.
            && original.DeclaringType?.IsGenericType == false
            // Dynamic assemblies can emit or change IL at runtime, so raw bytes are unreliable.
            && !original.Module.Assembly.IsDynamic
            // Custom patchers may not build wrappers from the original IL.
            && original.GetMethodPatcher()?.GetType() == typeof(ManagedMethodPatcher);
    }

    internal static bool TryRead(MethodBase original, out MethodBase[] callees)
    {
        callees = null;
        if (!CanRead(original))
        {
            return false;
        }

        byte[] il;
        try
        {
            il = original.GetMethodBody()?.GetILAsByteArray();
        }
        catch
        {
            return false;
        }

        if (il == null)
        {
            return false;
        }

        if (il.Length == 0)
        {
            callees = Array.Empty<MethodBase>();
            return true;
        }

        var module = original.Module;
        HashSet<MethodBase> found = null;
        var pos = 0;
        while (pos < il.Length)
        {
            var b = il[pos++];
            sbyte operandSize;
            var isDirectCall = false;
            if (b == 0xFE)
            {
                if (pos >= il.Length)
                {
                    return false;
                }
                operandSize = s_twoByteOperandSizes[il[pos++]];
            }
            else
            {
                operandSize = s_oneByteOperandSizes[b];
                isDirectCall = b is 0x28 or 0x6F or 0x73; // call, callvirt, newobj
            }

            if (operandSize == InvalidOpcode)
            {
                return false;
            }

            if (operandSize == SwitchOpcode)
            {
                if (pos + 4 > il.Length)
                {
                    return false;
                }
                var count = ReadInt32(il, pos);
                pos += 4;
                if (count < 0 || (long)pos + (long)count * 4 > il.Length)
                {
                    return false;
                }
                pos += count * 4;
                continue;
            }

            if (pos + operandSize > il.Length)
            {
                return false;
            }

            if (isDirectCall)
            {
                var token = ReadInt32(il, pos);
                MethodBase target;
                try
                {
                    target = module.ResolveMethod(token);
                }
                catch
                {
                    return false;
                }

                if (target != null && target != original)
                {
                    found ??= new HashSet<MethodBase>();
                    found.Add(target);
                }
            }

            pos += operandSize;
        }

        if (found == null)
        {
            callees = Array.Empty<MethodBase>();
            return true;
        }

        callees = new MethodBase[found.Count];
        found.CopyTo(callees);
        return true;
    }

    private static int ReadInt32(byte[] il, int offset)
    {
        return il[offset]
            | (il[offset + 1] << 8)
            | (il[offset + 2] << 16)
            | (il[offset + 3] << 24);
    }
}
