using System.Reflection;

namespace ModTek.Common;

internal interface IInjectorAssemblyLoader
{
    Assembly LoadInjectorAssembly(string path);
}
