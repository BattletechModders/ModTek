using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace ModTek.Preloader;

// Resolves Mono472 dependencies from lib/mono472 and shared ModTek libraries from lib/
// when Doorstop sets dll_search_path_override exclusively to lib/mono472.
internal static class Mono472AssemblyResolver
{
    [ThreadStatic]
    private static HashSet<string> s_resolving;

    private static string s_mono472Directory;
    private static string s_libDirectory;

    internal static void Install(string mono472Directory, string libDirectory)
    {
        s_mono472Directory = mono472Directory;
        s_libDirectory = libDirectory;
        AppDomain.CurrentDomain.AssemblyResolve += Resolve;
    }

    private static Assembly Resolve(object sender, ResolveEventArgs args)
    {
        var name = new AssemblyName(args.Name).Name;
        if (string.IsNullOrEmpty(name))
        {
            return null;
        }

        s_resolving ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!s_resolving.Add(name))
        {
            return null;
        }

        try
        {
            var path = Path.Combine(s_mono472Directory, name + ".dll");
            if (File.Exists(path))
            {
                return Assembly.LoadFile(path);
            }

            path = Path.Combine(s_libDirectory, name + ".dll");
            if (File.Exists(path))
            {
                return Assembly.LoadFile(path);
            }

            return null;
        }
        finally
        {
            s_resolving.Remove(name);
        }
    }
}
