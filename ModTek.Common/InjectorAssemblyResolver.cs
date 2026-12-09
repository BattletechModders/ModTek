using System;
using System.IO;
using System.Linq;
using System.Reflection;
using ModTek.Common.Globals;

namespace ModTek.Common;

// Injectors and their dependencies must target .NET Standard 2.0 so they can run in both
// the game preloader and MSBuild. Resolve their dependencies from shared lib, not the
// game-target directories that Cecil uses as input. Framework assemblies use normal probing.
// This fallback restricts paths; it does not validate target frameworks or restrict normal probing.
internal static class InjectorAssemblyResolver
{
    internal static string FindDependency(string name)
    {
        var path = Path.Combine(Paths.ModTekLibDirectory, name + ".dll");
        return File.Exists(path) ? path : null;
    }

    internal static Assembly Resolve(object sender, ResolveEventArgs args)
    {
        var name = new AssemblyName(args.Name).Name;
        if (string.IsNullOrEmpty(name))
        {
            return null;
        }

        // Some requests have a public key token even when the loaded assembly does not.
        var loaded = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == name);
        if (loaded != null)
        {
            return loaded;
        }

        var path = FindDependency(name);
        return path == null ? null : Assembly.LoadFrom(path);
    }
}
