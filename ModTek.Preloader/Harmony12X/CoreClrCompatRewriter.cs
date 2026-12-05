using System.Linq;
using ModTek.Preloader.Loader;
using Mono.Cecil;

namespace ModTek.Preloader.Harmony12X;

// Mono ignores two IL metadata quirks that CoreCLR rejects on load:
//  1. Pure-IL assemblies compiled with PlatformTarget=x86 (CorFlags ILOnly | Required32Bit): x64 CoreCLR throws
//     FileLoadException ("assembly architecture is not compatible"). Clearing Required32Bit yields AnyCPU.
//  2. Obfuscators such as ConfuserEx 1.2.0 nest helper types under the global <Module> TypeDef: CoreCLR throws
//     BadImageFormatException ("Enclosing type(s) not found"). Promoting them to top-level types preserves their
//     methods, nested children, and metadata tokens while keeping <Module> valid on CoreCLR.
internal static class CoreClrCompatRewriter
{
    internal static bool Patch(AssemblyDefinition assembly)
    {
        var changed = ClearRequired32Bit(assembly) | UnnestModuleTypes(assembly);
        return changed;
    }

    private static bool ClearRequired32Bit(AssemblyDefinition assembly)
    {
        var module = assembly.MainModule;
        if ((module.Attributes & ModuleAttributes.ILOnly) == 0
            || (module.Attributes & ModuleAttributes.Required32Bit) == 0)
        {
            return false;
        }

        module.Attributes &= ~ModuleAttributes.Required32Bit;
        Logger.Main.Log($"Assembly {assembly.Name.Name} cleared 32BITREQUIRED flag (pure IL -> AnyCPU).");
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

        Logger.Main.Log($"Assembly {assembly.Name.Name} promoted {nested.Count} type(s) nested under <Module> to top-level.");
        return true;
    }
}
