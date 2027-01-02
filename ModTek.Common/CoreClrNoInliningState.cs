using System.Collections.Concurrent;
using System.Reflection;

namespace ModTek.Common;

// Shared set of methods pre-marked NoInlining by the CoreCLR preloader before mod Init,
// read (and cleared) by ModTek's post-load caller rebuild pass to skip already-protected callees.
internal static class CoreClrNoInliningState
{
    internal static readonly ConcurrentDictionary<MethodBase, byte> PreMarkedMethods = new();

    private static bool CanMark(MethodBase method)
    {
        return method != null
               && !method.IsAbstract
               && !method.IsGenericMethodDefinition
               && method.DeclaringType?.IsGenericTypeDefinition != true;
    }

    internal static bool TryMark(MethodBase method)
    {
        return CanMark(method) && PreMarkedMethods.TryAdd(method, 0);
    }
}
