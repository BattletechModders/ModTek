using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using ModTek.Common.Globals;

namespace ModTek.Common.Utils;

internal static class AssemblyUtils
{
    internal const string OriginalPathMetadataKey = "ModTek.Internal.OriginalPath";
    internal const string ShimmedPathMetadataKey = "ModTek.Internal.ShimmedPath";

    private static readonly ConditionalWeakTable<Assembly, CachedPaths> PathCache = new();

    private sealed class CachedPaths
    {
        internal readonly string OriginalPath;
        internal readonly string ShimmedPath;

        internal CachedPaths(string originalPath, string shimmedPath)
        {
            OriginalPath = originalPath;
            ShimmedPath = shimmedPath;
        }
    }

    internal static string GetAssemblyName(MemberInfo method)
    {
        return method.DeclaringType?.Assembly.GetName().Name;
    }

    internal static string GetFullName(MemberInfo method)
    {
        return method.DeclaringType?.FullName + "." + method.Name;
    }

    internal static bool TryGetOriginalLocation(this Assembly assembly, out string originalPath)
    {
        if (assembly == null || assembly.IsDynamic)
        {
            originalPath = null;
            return false;
        }

        originalPath = PathCache.GetValue(assembly, ReadPathsFromMetadata).OriginalPath;
        return originalPath != null;
    }

    // Returns the actual file path loaded by the runtime (the shimmed DLL path when the assembly
    // was rewritten into AssembliesShimmed, otherwise assembly.Location directly).
    internal static string GetLoadedLocation(this Assembly assembly)
    {
        if (assembly == null || assembly.IsDynamic)
        {
            return string.Empty;
        }

        var shimmedPath = PathCache.GetValue(assembly, ReadPathsFromMetadata).ShimmedPath;
        return shimmedPath ?? assembly.Location;
    }

    private static CachedPaths ReadPathsFromMetadata(Assembly assembly)
    {
        string originalPath = null;
        string shimmedPath = null;
        try
        {
            foreach (var attr in assembly.GetCustomAttributes(typeof(AssemblyMetadataAttribute), inherit: false).OfType<AssemblyMetadataAttribute>())
            {
                if (string.IsNullOrEmpty(attr.Value))
                {
                    continue;
                }
                if (attr.Key == OriginalPathMetadataKey)
                {
                    originalPath = Path.GetFullPath(Path.Combine(Paths.BaseDirectory, attr.Value));
                }
                else if (attr.Key == ShimmedPathMetadataKey)
                {
                    shimmedPath = Path.GetFullPath(Path.Combine(Paths.BaseDirectory, attr.Value));
                }
            }
        }
        catch
        {
            // ignored
        }

        return new CachedPaths(originalPath, shimmedPath);
    }

    internal static string GetLocationOrName(Assembly assembly)
    {
        var name = assembly.GetName().Name;
        try
        {
            // actualPath points to the path of the loaded assembly (shimmed path if rewritten, otherwise Location)
            // location points to the path of the original assembly location
            // if shimmed, this can differ, see preloader fake assembly location setting
            string actualPath = null;
            if (!assembly.IsDynamic)
            {
                var raw = assembly.GetLoadedLocation();
                actualPath = string.IsNullOrWhiteSpace(raw) ? null : FileUtils.GetRelativePath(raw);
            }
            var location = string.IsNullOrWhiteSpace(assembly.Location) ? null : FileUtils.GetRelativePath(assembly.Location);

            var formatted = "";
            if (location == null || Path.GetFileNameWithoutExtension(location) != name)
            {
                formatted = name;
            }
            if (location != null)
            {
                if (formatted.Length > 0)
                {
                    formatted += " at ";
                }
                formatted += location;
            }
            if (actualPath != null && location != actualPath)
            {
                formatted += $" ({actualPath})";
            }
            return formatted;
        }
        catch
        {
            // ignored
        }
        return name;
    }
}
