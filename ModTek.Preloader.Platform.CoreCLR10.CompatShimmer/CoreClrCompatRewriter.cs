using System;
using System.Linq;
using Mono.Cecil;

namespace ModTek.Preloader.Platform.CoreCLR10.CompatShimmer;

// Rewrites mod assemblies so metadata and IL that Mono accepts also load and run on CoreCLR.
// Each rewriter documents the compatibility difference it handles.
internal static class CoreClrCompatRewriter
{
    internal static bool Patch(AssemblyDefinition assembly)
    {
        var changed = MakeAnyCpu(assembly) | UnnestModuleTypes(assembly) | DefineDynamicAssemblyRewriter.Patch(assembly);
        return changed;
    }

    // Pure-IL assemblies compiled for one CPU: PlatformTarget=x86 (CorFlags ILOnly | Required32Bit) fails on any 64-bit
    // CoreCLR, PlatformTarget=x64 fails on arm64 (Apple Silicon), both with FileLoadException ("assembly architecture is
    // not compatible"). An I386 header without Required32Bit is AnyCPU.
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

    // Obfuscators such as ConfuserEx 1.2.0 nest helper types under the global <Module> TypeDef: CoreCLR throws
    // BadImageFormatException ("Enclosing type(s) not found"). Promoting them to top-level types preserves their
    // methods, nested children, and metadata tokens while keeping <Module> valid on CoreCLR.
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
}
