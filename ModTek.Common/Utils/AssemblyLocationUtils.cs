using System;
using System.ComponentModel;
using System.IO;
using System.Reflection;
using ModTek.Common.Globals;

namespace ModTek.Common.Utils;

[EditorBrowsable(EditorBrowsableState.Never)]
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class ModTekInternalShimmedLocationAttribute : Attribute
{
    public string OriginalPath { get; }
    public string ShimmedPath { get; }

    public ModTekInternalShimmedLocationAttribute(string originalPath, string shimmedPath)
    {
        OriginalPath = originalPath;
        ShimmedPath = shimmedPath;
    }
}

internal static class AssemblyLocationUtils
{
    internal static bool TryGetOriginalLocation(this Assembly assembly, out string originalPath)
    {
        if (assembly != null && !assembly.IsDynamic)
        {
            var attr = GetShimmedLocationAttribute(assembly);
            if (!string.IsNullOrEmpty(attr?.OriginalPath))
            {
                originalPath = Path.GetFullPath(Path.Combine(Paths.BaseDirectory, attr.OriginalPath));
                return true;
            }
        }

        originalPath = null;
        return false;
    }

    // Returns the actual file path loaded by the runtime (the shimmed DLL path when the assembly
    // was rewritten into AssembliesShimmed, otherwise assembly.Location directly).
    internal static string GetLoadedLocation(this Assembly assembly)
    {
        if (assembly == null || assembly.IsDynamic)
        {
            return string.Empty;
        }

        var attr = GetShimmedLocationAttribute(assembly);
        if (!string.IsNullOrEmpty(attr?.ShimmedPath))
        {
            return Path.GetFullPath(Path.Combine(Paths.BaseDirectory, attr.ShimmedPath));
        }

        return assembly.Location;
    }

    private static ModTekInternalShimmedLocationAttribute GetShimmedLocationAttribute(Assembly assembly)
    {
        try
        {
            return assembly.GetCustomAttribute<ModTekInternalShimmedLocationAttribute>();
        }
        catch
        {
            return null;
        }
    }
}
