namespace ModTek.Preloader;

internal static class InjectorsIsolator
{
    internal static void Run()
    {
#if NET
        InjectorsLoadContext.Run();
#else
        InjectorsAppDomain.Run();
#endif
    }
}
