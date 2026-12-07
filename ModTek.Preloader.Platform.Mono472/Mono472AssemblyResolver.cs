using System;
using System.IO;
using System.Reflection;

namespace ModTek.Preloader;

// Resolves Mono472 dependencies from lib/mono472 and shared ModTek libraries from lib/.
// See doc/PRELOADER.md#runtime-library-layout for why dll_search_path_override targets lib/mono472/.
internal sealed class Mono472AssemblyResolver
{
    private readonly string _mono472Directory;
    private readonly string _libDirectory;
    private bool _installed;

    internal Mono472AssemblyResolver(string mono472Directory, string libDirectory)
    {
        _mono472Directory = mono472Directory;
        _libDirectory = libDirectory;
    }

    internal void Install()
    {
        if (_installed)
        {
            return;
        }

        _installed = true;
        AppDomain.CurrentDomain.AssemblyResolve += Resolve;
    }

    private Assembly Resolve(object sender, ResolveEventArgs args)
    {
        var name = new AssemblyName(args.Name).Name;
        if (string.IsNullOrEmpty(name))
        {
            return null;
        }

        var path = Path.Combine(_mono472Directory, name + ".dll");
        if (File.Exists(path))
        {
            return Assembly.LoadFile(path);
        }

        path = Path.Combine(_libDirectory, name + ".dll");
        if (File.Exists(path))
        {
            return Assembly.LoadFile(path);
        }

        return null;
    }
}
