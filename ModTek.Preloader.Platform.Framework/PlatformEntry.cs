namespace ModTek.Preloader;

public static class PlatformEntry
{
    // Called reflectively by Doorstop.Entrypoint.
    public static void Run()
    {
        Loader.Preloader.Run(new FrameworkPlatform());
    }
}
