using System.IO;
using ModTek.Common;
using Mono.Cecil;

namespace ModTek.Injectors;

internal static class AssemblyDirectoryLayoutExtensions
{
    internal static DefaultAssemblyResolver CreateReadOnlyResolver(this AssemblyDirectoryLayout layout)
    {
        var resolver = new DefaultAssemblyResolver();
        foreach (var existing in resolver.GetSearchDirectories())
        {
            resolver.RemoveSearchDirectory(existing);
        }
        foreach (var directory in layout.SearchDirectories)
        {
            if (Directory.Exists(directory))
            {
                resolver.AddSearchDirectory(directory);
            }
        }
        return resolver;
    }
}
