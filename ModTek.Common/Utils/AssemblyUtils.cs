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
                actualPath = string.IsNullOrWhiteSpace(raw) ? null : FormatLocation(raw);
            }
            var location = string.IsNullOrWhiteSpace(assembly.Location) ? null : FormatLocation(assembly.Location);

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

    // Mono/Unity can report fake non-filesystem locations such as data-0x...
    private static string FormatLocation(string raw)
    {
        return Path.IsPathRooted(raw) ? FileUtils.GetRelativePath(raw) : raw;
    }
}
