using System.Collections.Generic;

namespace ModTek.Compatibility;

// Shared contracts for implementations selected at runtime from the loaded dependency.
// This assembly intentionally has no dependency on Newtonsoft, Unity or game assemblies.
public interface IJsonPath<TToken, TFilter>
{
    int FilterCount { get; }
    TFilter GetFilter(int index);
    string GetFieldFilterName(TFilter filter);
    IEnumerable<TToken> Evaluate(TToken root);
    IEnumerable<TToken> ExecuteFilter(TFilter filter, TToken root, IEnumerable<TToken> current);
}

public interface IJsonPathFactory<TToken, TFilter>
{
    IJsonPath<TToken, TFilter> Parse(string expression);
}
