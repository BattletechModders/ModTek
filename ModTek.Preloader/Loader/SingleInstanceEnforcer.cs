using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using ModTek.Common.Globals;
using ModTek.Common.Utils;

namespace ModTek.Preloader.Loader;

internal static class SingleInstanceEnforcer
{
    private static FileStream LockFileStream;
    private static string LogPrefix => $"SingleInstanceEnforcer [pid={Process.GetCurrentProcess().Id}]:";

    internal static void Enforce()
    {
        FileUtils.CreateDirectoryForFile(Paths.PreloaderLockFile);
        try
        {
            Logger.Main.Log($"{LogPrefix} Locking");

            // FileShare.None holds an OS lock on Windows and Linux/macOS CoreCLR (flock on Unix).
            Retry(
                () =>
                {
                    LockFileStream = new FileStream(
                        Paths.PreloaderLockFile,
                        FileMode.OpenOrCreate,
                        FileAccess.Write,
                        FileShare.None,
                        4096,
                        FileOptions.SequentialScan
                    );
                },
                () => Logger.Main.Log($"{LogPrefix} Can't open or create, retrying")
            );

            // FileStream.Lock acquires fcntl(F_SETLK) on Mono and Linux CoreCLR, so Mono and CoreCLR contend
            // across Linux/Windows. On macOS CoreCLR throws PlatformNotSupportedException and relies on FileShare.None
            // (flock), while XNU flock and Mono's fcntl locks contend with each other on the same file.
            Retry(
                () =>
                {
                    try
                    {
                        LockFileStream.Lock(0, 0);
                    }
                    catch (PlatformNotSupportedException)
                    {
                    }
                },
                () => Logger.Main.Log($"{LogPrefix} Can't lock, retrying")
            );

            Logger.Main.Log($"{LogPrefix} Locked");

            // unlocks the lock file hopefully a bit earlier to avoid steam re-launch issues
            AppDomain.CurrentDomain.ProcessExit += (s, args) =>
            {
                Logger.Main.Log($"{LogPrefix} Unlocking");
                LockFileStream.Close();
                LockFileStream = null;
                Logger.Main.Log($"{LogPrefix} Unlocked");
            };
        }
        catch
        {
            Logger.Main.Log($"{LogPrefix} Another BattleTech process is locking {Paths.PreloaderLockFile}");
            throw;
        }
    }

    private const int RETRIES = 10;
    private static readonly TimeSpan SLEEP_TIMEOUT = TimeSpan.FromSeconds(1);
    private static void Retry(Action action, Action logRetry)
    {
        for (var i = 0; i <= RETRIES; i++)
        {
            try
            {
                action();
                break;
            }
            catch
            {
                if (i == RETRIES)
                {
                    throw;
                }
                logRetry();
                Thread.Sleep(SLEEP_TIMEOUT);
            }
        }
    }
}