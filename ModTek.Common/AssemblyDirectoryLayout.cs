using System;
using System.Collections.Generic;
using System.IO;
using ModTek.Common.Globals;

namespace ModTek.Common;

// One game target is supported per process; restart the host to use a different target.
// Mono's isolated injector AppDomain discovers its own instance from the same installation.
internal sealed class AssemblyDirectoryLayout
{
    private static readonly Lazy<AssemblyDirectoryLayout> Layout = new(() => new AssemblyDirectoryLayout());
    private AssemblyDirectoryLayout()
    {
        var target = DetectTarget();
        var searchDirectories = new List<string>();
        if (target == "u2018")
        {
            searchDirectories.Add(Path.Combine(Paths.ModTekLibDirectory, "u2018", "preloader-facades"));
        }
        searchDirectories.Add(Paths.AssembliesOverrideDirectory);
        searchDirectories.Add(Path.Combine(Paths.ModTekLibDirectory, target));
        searchDirectories.Add(Paths.ModTekLibDirectory);
        searchDirectories.Add(Paths.ManagedDirectory);
        if (target == "u7")
        {
            // CoreCLR framework assemblies live in the runtime directory, not Managed.
            var runtimeDirectory = Path.GetDirectoryName(typeof(object).Assembly.Location);
            if (!string.IsNullOrEmpty(runtimeDirectory))
            {
                searchDirectories.Add(runtimeDirectory);
            }
        }
        SearchDirectories = searchDirectories.AsReadOnly();
    }

    internal static AssemblyDirectoryLayout Instance => Layout.Value;

    internal IReadOnlyList<string> SearchDirectories { get; }

    internal string FindAssembly(string name)
    {
        foreach (var directory in SearchDirectories)
        {
            var path = Path.Combine(directory, name + ".dll");
            if (File.Exists(path))
            {
                return path;
            }
        }
        return null;
    }

    private static string DetectTarget()
    {
        var managed = Paths.ManagedDirectory;
        if (!File.Exists(Path.Combine(managed, "Assembly-CSharp.dll"))
            || !File.Exists(Path.Combine(managed, "UnityEngine.CoreModule.dll")))
        {
            throw new InvalidOperationException("Cannot identify the game target: game or Unity assemblies are missing from " + managed + ".");
        }

        var hasSystem = File.Exists(Path.Combine(managed, "System.dll"));
        if (!hasSystem || File.Exists(Path.Combine(managed, "System.Private.CoreLib.dll")))
        {
            return "u7";
        }
        return File.Exists(Path.Combine(managed, "netstandard.dll")) ? "u6" : "u2018";
    }
}
