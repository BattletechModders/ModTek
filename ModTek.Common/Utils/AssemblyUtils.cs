using System;
using System.IO;
using System.Reflection;

namespace ModTek.Common.Utils;

internal static class AssemblyUtils
{
    internal static string GetAssemblyName(MemberInfo method)
    {
        return method.DeclaringType?.Assembly.GetName().Name;
    }

    internal static string GetFullName(MemberInfo method)
    {
        return method.DeclaringType?.FullName + "." + method.Name;
    }

    // Returns the real loaded path (unpatched Assembly.Location via the platform's reverse patch, or
    // Assembly.CodeBase for standalone callers outside the preloader).
    internal static Func<Assembly, string> ActualLocationProvider { get; set; } = DefaultActualLocationProvider;

    private static string DefaultActualLocationProvider(Assembly assembly)
    {
        try
        {
            return assembly.CodeBase;
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }

    internal static string GetLocationOrName(Assembly assembly)
    {
        var name = assembly.GetName().Name;
        try
        {
            // actualPath points to the path of the loaded assembly (unpatched Location via ActualLocationProvider)
            // location points to the path of the original assembly location
            // if shimmed, this can differ, see preloader fake assembly location setting
            string actualPath = null;
            if (!assembly.IsDynamic)
            {
                var raw = ActualLocationProvider(assembly);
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