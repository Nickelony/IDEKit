using Nickelony.CodeKit.LanguageFeatures.Hierarchy;
using Nickelony.CodeKit.Text;

namespace Nickelony.Samples;

/// <summary>Answers the call hierarchy of the functions a document declares, from the calls its own text makes.</summary>
/// <remarks>
/// <para>
/// The provider builds a <see cref="FunctionCallGraph"/> when it prepares an item, and every item carries that graph, so an expansion asks
/// for nothing outside the item. The callers of a function include the top-level code, which appears as an item named
/// <see cref="FunctionCallGraph.ChunkName"/>.
/// </para>
/// <para>
/// The language-server provider of the sample answers the same requests from a server that offers them. LuaLS answers none, which is why
/// the in-process Lua language is the one that shows a hierarchy.
/// </para>
/// </remarks>
internal sealed class FunctionCallHierarchyProvider : ICallHierarchyProvider
{
	public Task<IReadOnlyList<HierarchyItem>> PrepareCallHierarchyAsync(HierarchyRequest request, CancellationToken cancellationToken = default)
	{
		FunctionCallGraph graph = FunctionCallGraph.Build(request.DocumentUri, request.DocumentText);

		IReadOnlyList<HierarchyItem> items = graph.FindFunctionAt(request.DocumentText, request.SymbolOffset) is { } function ? [graph.ToItem(function)] : [];

		return Task.FromResult(items);
	}

	public Task<IReadOnlyList<HierarchyCall>?> GetIncomingCallsAsync(HierarchyItem item, CancellationToken cancellationToken = default)
	{
		if (item.Data is not CallScopeReference reference)
			return Task.FromResult<IReadOnlyList<HierarchyCall>?>(null);

		FunctionCallGraph graph = reference.Graph;
		CallScope callee = graph.Scopes[reference.ScopeIndex];

		return Task.FromResult<IReadOnlyList<HierarchyCall>?>(
			[
				.. graph
					.Calls.Where(call => call.Callee == callee)
					.GroupBy(call => call.Caller)
					.Select(group => new HierarchyCall(graph.ToItem(group.Key), [.. group.Select(call => graph.ToPositionRange(call.Site))])),
			]
		);
	}

	public Task<IReadOnlyList<HierarchyCall>?> GetOutgoingCallsAsync(HierarchyItem item, CancellationToken cancellationToken = default)
	{
		if (item.Data is not CallScopeReference reference)
			return Task.FromResult<IReadOnlyList<HierarchyCall>?>(null);

		FunctionCallGraph graph = reference.Graph;
		CallScope caller = graph.Scopes[reference.ScopeIndex];

		return Task.FromResult<IReadOnlyList<HierarchyCall>?>(
			[
				.. graph
					.Calls.Where(call => call.Caller == caller)
					.GroupBy(call => call.Callee)
					.Select(group => new HierarchyCall(graph.ToItem(group.Key), [.. group.Select(call => graph.ToPositionRange(call.Site))])),
			]
		);
	}
}
