using System;
using System.IO;
using System.Reflection;
using ModTek.Common;

namespace ModTek.Preloader;

// AssemblyResolve is a fallback; Mono's process and AppDomain probing happens first.
internal sealed class Mono472AssemblyResolver
{
    private bool _installed;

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

        var path = AssemblyDirectoryLayout.Instance.FindAssembly(name);
        return path == null ? null : Assembly.LoadFile(path);
    }
}
