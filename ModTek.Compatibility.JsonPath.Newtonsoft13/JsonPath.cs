using System.Collections.Generic;
using ModTek.Compatibility;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Linq.JsonPath;

namespace ModTek.Compatibility.JsonPath;

public sealed class JsonPathFactory : IJsonPathFactory<JToken, object>
{
    public IJsonPath<JToken, object> Parse(string expression)
    {
        return new JsonPath(new JPath(expression));
    }
}

internal sealed class JsonPath : IJsonPath<JToken, object>
{
    private static readonly JsonSelectSettings NoErrorWhenNoMatch = new()
    {
        ErrorWhenNoMatch = false
    };

    private readonly JPath _jPath;

    internal JsonPath(JPath jPath)
    {
        _jPath = jPath;
    }

    public int FilterCount => _jPath.Filters.Count;

    public object GetFilter(int index)
    {
        return _jPath.Filters[index];
    }

    public string GetFieldFilterName(object filter)
    {
        return (filter as FieldFilter)?.Name;
    }

    public IEnumerable<JToken> Evaluate(JToken root)
    {
        return JPath.Evaluate(_jPath.Filters, root, root, NoErrorWhenNoMatch);
    }

    public IEnumerable<JToken> ExecuteFilter(object filter, JToken root, IEnumerable<JToken> current)
    {
        return ((PathFilter)filter).ExecuteFilter(root, current, NoErrorWhenNoMatch);
    }
}
