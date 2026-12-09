using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Versioning;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;
using ModTek.Common;
using ModTek.Injectors;

namespace ModTek.InjectorsTask;

/*
 * see https://learn.microsoft.com/en-us/visualstudio/msbuild/tutorial-custom-task-code-generation?view=vs-2022#generate-a-console-app-and-use-the-custom-task
 * see https://github.com/krafs/Publicizer/blob/main/src/Publicizer/Krafs.Publicizer.targets and props
 * - run before Rafs.Publicizer
 *   - needs to modify the references? or just push them ahead so they are found?
 *   - see Rafs ReferencePathsToDelete and ReferencePathsToAdd and ReferencePaths etc....
 */
public class ModTekInjectorsRunner : Task
{
    [Required]
    public ITaskItem[] ReferencePaths { get; set; } = null!;

    [Output]
    public ITaskItem[] ReferencePathsToDelete { get; set; } = [];

    [Output]
    public ITaskItem[] ReferencePathsToAdd { get; set; } = [];

    public override bool Execute()
    {
        try
        {
            ExecuteInternal();
        }
        catch (Exception ex)
        {
            Log.LogWarning($"{Environment.OSVersion} ; CLR {Environment.Version} ; {System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}");
            Log.LogErrorFromException(ex, true, true, null);

            var baseLocation = Path.GetFullPath(Path.Combine(Assembly.GetExecutingAssembly().Location, "..", "..", "..", ".."));
            var assemblies = AppDomain.CurrentDomain.GetAssemblies()
                .OrderBy(assembly => assembly.GetName().Name)
                .Where(assembly => Path.GetFullPath(assembly.Location).StartsWith(baseLocation));
            foreach (var assembly in assemblies)
            {
                var targetFramework = assembly.GetCustomAttribute(typeof(TargetFrameworkAttribute)) as TargetFrameworkAttribute;
                Log.LogWarning($"{targetFramework?.FrameworkDisplayName ?? "??"} {assembly.GetName().Name} {assembly.GetName().Version} {assembly.Location}");
            }
        }
        return !Log.HasLoggedErrors;
    }

    private void ExecuteInternal()
    {
        // Injectors and their dependencies target .NET Standard 2.0 so the same injector
        // can run in this MSBuild host and in the game's isolated injector context.
        var currentDomain = AppDomain.CurrentDomain;
        ResolveEventHandler resolver = (_, args) =>
        {
            var assembly = InjectorAssemblyResolver.Resolve(_, args);
            if (assembly != null)
            {
                Log.LogMessage($"Resolved assembly {assembly.Location} for {args.RequestingAssembly?.FullName}");
            }
            else
            {
                Log.LogWarning($"Could not find assembly {new AssemblyName(args.Name).Name} for {args.RequestingAssembly?.FullName}");
            }
            return assembly;
        };
        currentDomain.AssemblyResolve += resolver;
        try
        {
            Runner.Run(new MsBuildInjectorAssemblyLoader());
        }
        finally
        {
            currentDomain.AssemblyResolve -= resolver;
        }

        var referencePathsToAdd = new List<ITaskItem>();
        var referencePathsToDelete = new List<ITaskItem>();
        foreach (var path in Runner.GetInjectedPaths())
        {
            var filename = Path.GetFileNameWithoutExtension(path);
            foreach (var referencePath in ReferencePaths)
            {
                if (filename == referencePath.FileName())
                {
                    var newReference = new TaskItem(path);
                    referencePathsToAdd.Add(newReference);
                    referencePathsToDelete.Add(referencePath);
                    break;
                }
            }
        }
        ReferencePathsToDelete = referencePathsToDelete.ToArray();
        ReferencePathsToAdd = referencePathsToAdd.ToArray();
    }

    private sealed class MsBuildInjectorAssemblyLoader : IInjectorAssemblyLoader
    {
        public IReadOnlyCollection<string> AlreadyLoadedAssemblies => AppDomain.CurrentDomain.GetAssemblies()
            .Select(a => a.GetName().Name)
            .Where(name => !string.IsNullOrEmpty(name))
            .ToArray();

        public Assembly LoadInjectorAssembly(string path)
        {
            return Assembly.LoadFrom(path);
        }
    }
}
