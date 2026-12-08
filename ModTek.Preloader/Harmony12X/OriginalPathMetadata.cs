using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using ModTek.Common.Globals;
using ModTek.Common.Utils;
using Mono.Cecil;

namespace ModTek.Preloader.Harmony12X;

// Embeds the pre-shim path (relative to Paths.BaseDirectory, the parent of Mods) as assembly metadata
// on rewritten assemblies so Assembly.Location and Assembly.CodeBase can report the original path
// without relying on name-keyed lookup tables.
internal static class OriginalPathMetadata
{
    internal const string MetadataKey = "ModTek.Internal.OriginalPath";

    private static readonly ConditionalWeakTable<Assembly, CachedPath> Cache = new();

    private sealed class CachedPath
    {
        internal readonly string Path;

        internal CachedPath(string path)
        {
            Path = path;
        }
    }

    internal static void Embed(AssemblyDefinition assemblyDefinition, string originalAbsolutePath)
    {
        var module = assemblyDefinition.MainModule;
        var relativePath = FileUtils.GetRealRelativePath(originalAbsolutePath, Paths.BaseDirectory)
            .Replace('\\', '/');

        for (var i = assemblyDefinition.CustomAttributes.Count - 1; i >= 0; i--)
        {
            var existing = assemblyDefinition.CustomAttributes[i];
            if (existing.AttributeType.FullName == typeof(AssemblyMetadataAttribute).FullName
                && existing.ConstructorArguments.Count == 2
                && existing.ConstructorArguments[0].Value as string == MetadataKey)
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

        var attribute = new CustomAttribute(ctor);
        attribute.ConstructorArguments.Add(new CustomAttributeArgument(module.TypeSystem.String, MetadataKey));
        attribute.ConstructorArguments.Add(new CustomAttributeArgument(module.TypeSystem.String, relativePath));
        assemblyDefinition.CustomAttributes.Add(attribute);
    }

    internal static bool TryGetOriginalPath(Assembly assembly, out string originalPath)
    {
        if (assembly == null || assembly.IsDynamic)
        {
            originalPath = null;
            return false;
        }

        var cached = Cache.GetValue(assembly, ResolveFromMetadata);
        originalPath = cached.Path;
        return originalPath != null;
    }

    private static CachedPath ResolveFromMetadata(Assembly assembly)
    {
        try
        {
            var attr = assembly
                .GetCustomAttributes(typeof(AssemblyMetadataAttribute), inherit: false)
                .OfType<AssemblyMetadataAttribute>()
                .FirstOrDefault(a => a.Key == MetadataKey);

            if (attr != null && !string.IsNullOrEmpty(attr.Value))
            {
                return new CachedPath(Path.GetFullPath(Path.Combine(Paths.BaseDirectory, attr.Value)));
            }
        }
        catch
        {
            // ignored
        }

        return new CachedPath(null);
    }
}
