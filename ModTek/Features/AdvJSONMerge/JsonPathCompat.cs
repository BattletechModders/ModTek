using System;
using System.IO;
using System.Reflection;
using ModTek.Common;
using ModTek.Compatibility;
using Newtonsoft.Json.Linq;

namespace ModTek.Features.AdvJSONMerge;

// Newtonsoft 10 and 13 have incompatible internal JSONPath APIs. Select the implementation
// compiled against the Newtonsoft assembly the game actually loaded, so one shared ModTek.dll
// works with either game version and with AssembliesOverride. Only the compatibility factory
// is activated by reflection; no Newtonsoft API is accessed through reflection.
internal static class JsonPathCompat
{
    private const string FactoryTypeName = "ModTek.Compatibility.JsonPath.JsonPathFactory";
    private static readonly Lazy<IJsonPathFactory<JToken, object>> Factory = new(LoadFactory);

    internal static IJsonPath<JToken, object> Parse(string expression)
    {
        return Factory.Value.Parse(expression);
    }

    private static IJsonPathFactory<JToken, object> LoadFactory()
    {
        var version = typeof(JToken).Assembly.GetName().Version;
        var assemblyName = version?.Major switch
        {
            10 => "ModTek.Compatibility.JsonPath.Newtonsoft10",
            13 => "ModTek.Compatibility.JsonPath.Newtonsoft13",
            _ => throw new NotSupportedException($"Unsupported Newtonsoft.Json version {version}.")
        };

        var path = AssemblyDirectoryLayout.Instance.FindAssembly(assemblyName)
            ?? throw new FileNotFoundException($"Could not find {assemblyName}.dll in the assembly search paths.");
        var assembly = Assembly.LoadFrom(path);
        var type = assembly.GetType(FactoryTypeName, throwOnError: true);
        return (IJsonPathFactory<JToken, object>)Activator.CreateInstance(type);
    }
}
