using System.Reflection;
using ModTek.Common.Globals;
using ModTek.Common.Utils;
using Mono.Cecil;

namespace ModTek.Preloader.Harmony12X;

// Embeds the pre-shim and shimmed paths (relative to Paths.BaseDirectory, the parent of Mods)
// as assembly metadata on rewritten assemblies so Assembly.Location / Assembly.CodeBase can
// report the original path and AssemblyUtils.GetLoadedLocation can still recover the shimmed path
// without reverse-patching or thread-static workarounds.
internal static class OriginalPathMetadata
{
    internal static void Embed(AssemblyDefinition assemblyDefinition, string originalAbsolutePath, string shimmedAbsolutePath)
    {
        var module = assemblyDefinition.MainModule;
        var originalRelative = FileUtils.GetRealRelativePath(originalAbsolutePath, Paths.BaseDirectory).Replace('\\', '/');
        var shimmedRelative = FileUtils.GetRealRelativePath(shimmedAbsolutePath, Paths.BaseDirectory).Replace('\\', '/');

        for (var i = assemblyDefinition.CustomAttributes.Count - 1; i >= 0; i--)
        {
            var existing = assemblyDefinition.CustomAttributes[i];
            if (existing.AttributeType.FullName == typeof(AssemblyMetadataAttribute).FullName
                && existing.ConstructorArguments.Count == 2
                && existing.ConstructorArguments[0].Value is string key
                && (key == AssemblyUtils.OriginalPathMetadataKey || key == AssemblyUtils.ShimmedPathMetadataKey))
            {
                assemblyDefinition.CustomAttributes.RemoveAt(i);
            }
        }

        var attrType = new TypeReference("System.Reflection", nameof(AssemblyMetadataAttribute), module, module.TypeSystem.CoreLibrary);
        var ctor = new MethodReference(".ctor", module.TypeSystem.Void, attrType)
        {
            HasThis = true
        };
        ctor.Parameters.Add(new ParameterDefinition("key", Mono.Cecil.ParameterAttributes.None, module.TypeSystem.String));
        ctor.Parameters.Add(new ParameterDefinition("value", Mono.Cecil.ParameterAttributes.None, module.TypeSystem.String));

        AddMetadata(assemblyDefinition, module, ctor, AssemblyUtils.OriginalPathMetadataKey, originalRelative);
        AddMetadata(assemblyDefinition, module, ctor, AssemblyUtils.ShimmedPathMetadataKey, shimmedRelative);
    }

    private static void AddMetadata(AssemblyDefinition assemblyDefinition, ModuleDefinition module, MethodReference ctor, string key, string value)
    {
        var attribute = new CustomAttribute(ctor);
        attribute.ConstructorArguments.Add(new CustomAttributeArgument(module.TypeSystem.String, key));
        attribute.ConstructorArguments.Add(new CustomAttributeArgument(module.TypeSystem.String, value));
        assemblyDefinition.CustomAttributes.Add(attribute);
    }
}
