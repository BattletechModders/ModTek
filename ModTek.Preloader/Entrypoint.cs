using System;
using System.IO;
using System.Linq;
using System.Reflection;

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
        var isCoreClr = Type.GetType("System.Runtime.Loader.AssemblyLoadContext") != null
                        || Type.GetType("System.Runtime.Loader.AssemblyLoadContext, System.Runtime.Loader") != null;
        var libDir = Path.GetDirectoryName(typeof(Entrypoint).Assembly.Location);
        // lib/ holds shared assemblies (netstandard2.0 plus net472 assemblies whose APIs run on both runtimes);
        // mono472/ holds Unity Mono (4.7.2 API + netstandard.dll facade); coreclr10/ holds .NET 10 CoreCLR deps.
        var platformFile = isCoreClr
            ? Path.Combine(libDir, "coreclr10", "ModTek.Preloader.Platform.CoreCLR10.dll")
            : Path.Combine(libDir, "mono472", "ModTek.Preloader.Platform.Mono472.dll");

        // on CoreCLR Assembly.LoadFrom loads into AssemblyLoadContext.Default
        var platformAssembly = Assembly.LoadFrom(platformFile);
        var platformEntry = platformAssembly.GetType("ModTek.Preloader.PlatformEntry", throwOnError: true);
        var run = platformEntry.GetMethod("Run", BindingFlags.Public | BindingFlags.Static);
        try
        {
            run.Invoke(null, null);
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
        Directory.CreateDirectory(Path.GetDirectoryName(logFile));
        using var stream = File.Open(logFile, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        using var writer = new StreamWriter(stream);
        writer.WriteLine(message);
    }
}
