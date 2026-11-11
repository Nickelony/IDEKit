namespace Nickelony.Samples;

/// <summary>The data of a hierarchy item the sample makes: the graph it came from and its scope.</summary>
/// <param name="Graph">The graph that holds the scope.</param>
/// <param name="ScopeIndex">The position of the scope in <see cref="FunctionCallGraph.Scopes"/>.</param>
internal sealed record CallScopeReference(FunctionCallGraph Graph, int ScopeIndex);
