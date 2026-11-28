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

            Retry(
                () =>
                {
                    LockFileStream = new FileStream(
                        Paths.PreloaderLockFile,
                        FileMode.OpenOrCreate,
                        FileAccess.Write,
                        FileShare.None, // this is only supported on windows
                        4096,
                        FileOptions.SequentialScan
                    );
                },
                () => Logger.Main.Log($"{LogPrefix} Can't open or create, retrying")
            );

#if NET
            // FileStream.Lock throws PlatformNotSupportedException on macOS under CoreCLR; FileShare.None already uses flock there
            if (!OperatingSystem.IsMacOS())
            {
                Retry(
                    () => LockFileStream.Lock(0, 0),
                    () => Logger.Main.Log($"{LogPrefix} Can't lock, retrying")
                );
            }
#else
            // this should be supported on every platform
            Retry(
                () => LockFileStream.Lock(0, 0),
                () => Logger.Main.Log($"{LogPrefix} Can't lock, retrying")
            );
#endif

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