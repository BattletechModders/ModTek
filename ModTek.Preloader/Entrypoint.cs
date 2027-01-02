using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using ModTek.Common.Utils;

// ReSharper disable once CheckNamespace
namespace Doorstop;

// ReSharper disable once UnusedMember.Global
class Entrypoint
{
    // ReSharper disable once UnusedMember.Global
    public static void Start()
    {
        try
        {
            Run();
        }
        catch (Exception e)
        {
            var message = "Exiting the game, preloader failed: " + e;
            if (e is BadImageFormatException e3)
            {
                message += "\n" + e3.FileName + " " + e3.FusionLog;
            }
            if (e is ReflectionTypeLoadException e2)
            {
                message += Environment.NewLine + e2.Message;
                if (e2.Types != null)
                {
                    try
                    {
                        message += string.Join(Environment.NewLine, e2.Types.Select(t => t.FullName));
                    }
                    catch (Exception ex)
                    {
                        message += Environment.NewLine + ex;
                    }
                }
                message += string.Join(Environment.NewLine, e2.LoaderExceptions.Select(x => x.ToString()));
            }
            try { Console.Error.WriteLine(message); } catch { /* ignored */ }
            try { AppendPreloaderLog(message); } catch { /* ignored */ }
            Environment.Exit(0);
        }
    }

    // kept separate from Start() so test harnesses can invoke it and inspect exceptions
    internal static void Run()
    {
        var libDir = Path.GetDirectoryName(typeof(Entrypoint).Assembly.Location);
        // This bootstrap assembly has a fixed shared location; no game or optional dependency is loaded here.
        Assembly.LoadFrom(Path.Combine(libDir, "ModTek.Common.dll"));
        RunWithCommon();
    }

    // JIT resolves assembly references when compiling a method, before its code runs; keep this no-inlined so the
    // caller's assembly setup runs first.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void RunWithCommon()
    {
        var isMono = RuntimeUtils.IsMono;
        var platformAssemblyName = isMono ? "ModTek.Preloader.Platform.Mono472" : "ModTek.Preloader.Platform.CoreCLR10";
        var platformTypeName = isMono ? "ModTek.Preloader.Mono472Platform" : "ModTek.Preloader.CoreClrPlatform";
        // Keep this message free of interpolated string handlers: the platform resolver is not installed yet.
        var platformFile = Path.Combine(Path.GetDirectoryName(typeof(Entrypoint).Assembly.Location)!, platformAssemblyName + ".dll");
        if (!File.Exists(platformFile))
        {
            throw new FileNotFoundException("Could not find " + platformFile + " for the preloader runtime.");
        }

        // on CoreCLR Assembly.LoadFrom loads into AssemblyLoadContext.Default
        var platformAssembly = Assembly.LoadFrom(platformFile);
        var platformEntry = platformAssembly.GetType(platformTypeName, throwOnError: true);
        var run = platformEntry.GetMethod("Run", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
        try
        {
            run!.Invoke(null, null);
        }
        catch (TargetInvocationException e) when (e.InnerException != null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e.InnerException).Throw();
        }
    }

    private static void AppendPreloaderLog(string message)
    {
        var libDir = Path.GetDirectoryName(typeof(Entrypoint).Assembly.Location);
        var logFile = Path.GetFullPath(Path.Combine(libDir, "..", "..", ".modtek", "ModTekPreloader.log"));
        Directory.CreateDirectory(Path.GetDirectoryName(logFile)!);
        using var stream = File.Open(logFile, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        using var writer = new StreamWriter(stream);
        writer.WriteLine(message);
    }
}
