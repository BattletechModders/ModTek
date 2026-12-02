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

    // Registered by CoreClrPlatform so diagnostics can read the real loaded path (e.g. AssembliesShimmed)
    // without relying on obsolete Assembly.CodeBase while Assembly.Location stays faked for mods.
    internal static Func<Assembly, string> ActualLocationProvider;

    internal static string GetLocationOrName(Assembly assembly)
    {
        var name = assembly.GetName().Name;
        try
        {
            // actualPath points to the path of the loaded assembly (CodeBase on Framework/Mono, unpatched Location on CoreCLR)
            // location points to the path of the original assembly location
            // if shimmed, this can differ, see preloader fake assembly location setting
            string actualPath = null;
            if (!assembly.IsDynamic)
            {
                if (ActualLocationProvider != null)
                {
                    var raw = ActualLocationProvider(assembly);
                    actualPath = string.IsNullOrWhiteSpace(raw) ? null : FileUtils.GetRelativePath(raw);
                }
                else
                {
                    try
                    {
                        actualPath = string.IsNullOrWhiteSpace(assembly.CodeBase) ? null : FileUtils.GetRelativePath(assembly.CodeBase);
                    }
                    catch (NotSupportedException)
                    {
                    }
                }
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