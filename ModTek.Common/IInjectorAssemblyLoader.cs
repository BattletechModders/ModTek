using System.Reflection;

namespace ModTek.Common;

internal interface IInjectorAssemblyLoader
{
    string PlatformLibDirectory { get; }

    Assembly LoadInjectorAssembly(string path);
}
