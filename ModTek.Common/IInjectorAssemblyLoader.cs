using System.Collections.Generic;
using System.Reflection;

namespace ModTek.Common;

internal interface IInjectorAssemblyLoader
{
    AssemblyDirectoryLayout DirectoryLayout { get; }

    IReadOnlyCollection<string> AlreadyLoadedAssemblies { get; }

    Assembly LoadInjectorAssembly(string path);
}
