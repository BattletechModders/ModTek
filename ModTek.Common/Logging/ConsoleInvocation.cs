using System;
using System.Diagnostics;
using System.IO;

namespace ModTek.Common.Logging;

// Runs an injector or shimmer entrypoint with console output redirected and a timed log line.
// Exceptions are logged with the plugin kind/name and rethrown so the caller keeps control over abort semantics.
internal static class ConsoleInvocation
{
    internal static void Run(SimpleLogger logger, string kind, string name, Action action)
    {
        using var errorLogger = new ConsoleLoggerAdapter(logger) { Prefix = $"{name} Error: " };
        using var infoLogger = new ConsoleLoggerAdapter(logger) { Prefix = $"{name}: " };

        var originalConsoleOut = Console.Out;
        var originalConsoleError = Console.Error;
        Console.SetOut(infoLogger);
        Console.SetError(errorLogger);

        var sw = Stopwatch.StartNew();
        try
        {
            action();
        }
        catch (Exception ex)
        {
            logger.Log($"{kind} {name} threw an exception: " + ex);
            throw;
        }
        finally
        {
            logger.Log($"{kind} {name} ran for {sw.ElapsedMilliseconds}ms");
            Console.SetOut(originalConsoleOut);
            Console.SetError(originalConsoleError);
        }
    }
}
