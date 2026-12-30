using System;
using ModTek.Preloader.AssemblyResolution;

namespace ModTek.Preloader.Shimmers;

internal sealed class ShimInjector
{
    private readonly AssemblyResolver _resolver;

    internal ShimInjector(AssemblyResolver resolver)
    {
        _resolver = resolver;
    }

    internal void InjectPath(ref string assemblyFile)
    {
        if (string.IsNullOrEmpty(assemblyFile) || _resolver == null)
        {
            return;
        }
        _resolver.InjectShimIfNecessary(ref assemblyFile);
    }

    internal void InjectBytes(ref byte[] rawAssembly)
    {
        try
        {
            _resolver?.ShimmerService?.InjectShimIfNecessary(ref rawAssembly);
        }
        catch (Exception e)
        {
            Logger.Main.Log("Exception injecting shim: " + e);
        }
    }
}
