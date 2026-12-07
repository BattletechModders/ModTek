using System.Collections.Generic;
using System.Reflection;

namespace ModTek.Common;

// Shared set of methods pre-marked NoInlining by the CoreCLR10 preloader before mod Init,
// read (and cleared) by ModTek's post-load caller rebuild pass to skip already-protected callees.
internal static class CoreClrInliningState
{
    internal static readonly HashSet<MethodBase> PreMarkedMethods = new();
}
