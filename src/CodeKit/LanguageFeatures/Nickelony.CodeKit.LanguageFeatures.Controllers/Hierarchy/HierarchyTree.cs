using Nickelony.CodeKit.LanguageFeatures.Hierarchy;
using Nickelony.Toolkit.AsyncCoordination.Callbacks;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Hierarchy;

/// <summary>A call or type hierarchy that loads one level below a node each time a host expands it.</summary>
/// <remarks>
/// <para>
/// The roots are the items the provider prepared at the symbol. <see cref="ExpandAsync"/> asks the provider
/// for the children of a node once, so collapsing and expanding a node again sends no request, and a recursive
/// call chain stays finite because nothing below an unexpanded node exists. A view binds to <see cref="VisibleNodes"/>
/// and rebuilds its rows when <see cref="Changed"/> is raised.
/// </para>
/// <para>
/// A tree belongs to one thread, such as the UI thread: the continuation of an awaited expansion returns to the context
/// that awaited it, and <see cref="Changed"/> is raised there.
/// </para>
/// </remarks>
public sealed class HierarchyTree
{
	private readonly Func<HierarchyItem, CancellationToken, Task<IReadOnlyList<HierarchyCall>?>> _expandAsync;

	private HierarchyTree(
		HierarchyDirection kind,
		IReadOnlyList<HierarchyItem> items,
		Func<HierarchyItem, CancellationToken, Task<IReadOnlyList<HierarchyCall>?>> expandAsync
	)
	{
		Direction = kind;
		_expandAsync = expandAsync;
		Roots = [.. items.Select(item => new HierarchyNode(parent: null, item, callRanges: []))];
	}

	/// <summary>Raised after the roots, the loading state or the expansion of a node changed.</summary>
	/// <remarks>
	/// An exception of a handler reaches the caller of <see cref="ExpandAsync"/> or <see cref="Collapse"/>,
	/// except when a request that throws ends the load, where the exception of the request is the one that reaches
	/// the caller.
	/// </remarks>
	public event EventHandler? Changed;

	/// <summary>Which side of an item the tree lists below it.</summary>
	public HierarchyDirection Direction { get; }

	/// <summary>
	/// The nodes of the items the provider prepared, which is empty when the symbol has no hierarchy.
	/// </summary>
	public IReadOnlyList<HierarchyNode> Roots { get; }

	/// <summary>The nodes a view shows, in display order: each root, followed by the expanded nodes below it.</summary>
	public IReadOnlyList<HierarchyNode> VisibleNodes
	{
		get
		{
			List<HierarchyNode> rows = [];

			foreach (HierarchyNode root in Roots)
				AddVisible(root, rows);

			return rows;
		}
	}

	/// <summary>
	/// Prepares the call hierarchy at a symbol and returns a tree that lists the callers or the callees
	/// below each item.
	/// </summary>
	/// <param name="provider">Answers the prepare request and the expansion requests.</param>
	/// <param name="request">The document and the symbol offset.</param>
	/// <param name="direction">
	/// <see cref="HierarchyDirection.IncomingCalls"/> or <see cref="HierarchyDirection.OutgoingCalls"/>.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the prepare request.</param>
	/// <returns>The tree, whose <see cref="Roots"/> are empty when the provider prepared no item.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="provider"/> or <paramref name="request"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="direction"/> is neither of the two call kinds.
	/// </exception>
	public static async Task<HierarchyTree> OpenCallsAsync(
		ICallHierarchyProvider provider,
		HierarchyRequest request,
		HierarchyDirection direction,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(provider);
		ArgumentNullException.ThrowIfNull(request);

		if (direction is not (HierarchyDirection.IncomingCalls or HierarchyDirection.OutgoingCalls))
			throw new ArgumentOutOfRangeException(nameof(direction), direction, "A call hierarchy lists the incoming or the outgoing calls.");

		IReadOnlyList<HierarchyItem> items = await provider.PrepareCallHierarchyAsync(request, cancellationToken).ConfigureAwait(true);

		return new HierarchyTree(
			direction,
			items,

			expandAsync: (item, token) =>
				direction == HierarchyDirection.IncomingCalls ? provider.GetIncomingCallsAsync(item, token) : provider.GetOutgoingCallsAsync(item, token)
		);
	}

	/// <summary>
	/// Prepares the type hierarchy at a symbol and returns a tree that lists the supertypes or the subtypes
	/// below each item.
	/// </summary>
	/// <param name="provider">Answers the prepare request and the expansion requests.</param>
	/// <param name="request">The document and the symbol offset.</param>
	/// <param name="direction">
	/// <see cref="HierarchyDirection.Supertypes"/> or <see cref="HierarchyDirection.Subtypes"/>.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the prepare request.</param>
	/// <returns>The tree, whose <see cref="Roots"/> are empty when the provider prepared no item.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="provider"/> or <paramref name="request"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="direction"/> is neither of the two type kinds.
	/// </exception>
	public static async Task<HierarchyTree> OpenTypesAsync(
		ITypeHierarchyProvider provider,
		HierarchyRequest request,
		HierarchyDirection direction,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(provider);
		ArgumentNullException.ThrowIfNull(request);

		if (direction is not (HierarchyDirection.Supertypes or HierarchyDirection.Subtypes))
			throw new ArgumentOutOfRangeException(nameof(direction), direction, "A type hierarchy lists the supertypes or the subtypes.");

		IReadOnlyList<HierarchyItem> items = await provider.PrepareTypeHierarchyAsync(request, cancellationToken).ConfigureAwait(true);

		return new HierarchyTree(
			direction,
			items,

			expandAsync: async (item, token) =>
			{
				IReadOnlyList<HierarchyItem>? types =
					direction == HierarchyDirection.Supertypes
						? await provider.GetSupertypesAsync(item, token).ConfigureAwait(true)
						: await provider.GetSubtypesAsync(item, token).ConfigureAwait(true);

				return types is null ? null : [.. types.Select(type => new HierarchyCall(type, []))];
			}
		);
	}

	/// <summary>Shows the children of a node, asking the provider for them the first time.</summary>
	/// <param name="node">A node of this tree.</param>
	/// <param name="cancellationToken">
	/// A token that can cancel the request. A node that is already loading joins that request, which the token
	/// of the first call governs.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the node is expanded; <see langword="false"/> when the provider had no answer,
	/// so a later call asks again.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">
	/// <paramref name="cancellationToken"/> is canceled while this call sends the request.
	/// </exception>
	public async Task<bool> ExpandAsync(HierarchyNode node, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(node);

		if (node.Children is null && !await LoadAsync(node, cancellationToken).ConfigureAwait(true))
			return false;

		node.IsExpanded = true;
		Changed?.Invoke(this, EventArgs.Empty);

		return true;
	}

	/// <summary>
	/// Hides the children of a node; the children stay loaded, so expanding the node again sends no request.
	/// </summary>
	/// <param name="node">A node of this tree.</param>
	/// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
	public void Collapse(HierarchyNode node)
	{
		ArgumentNullException.ThrowIfNull(node);

		if (!node.IsExpanded)
			return;

		node.IsExpanded = false;
		Changed?.Invoke(this, EventArgs.Empty);
	}

	private async Task<bool> LoadAsync(HierarchyNode node, CancellationToken cancellationToken)
	{
		if (node.InFlightLoad is { } inFlight)
			return await inFlight.ConfigureAwait(true);

		var source = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		node.InFlightLoad = source.Task;
		Changed?.Invoke(this, EventArgs.Empty);

		bool loaded = false;
		bool isFailing = false;

		try
		{
			if (await _expandAsync(node.Item, cancellationToken).ConfigureAwait(true) is { } calls)
			{
				node.Children = [.. calls.Select(call => new HierarchyNode(node, call.Item, call.CallRanges))];
				loaded = true;
			}
		}
		catch
		{
			isFailing = true;
			throw;
		}
		finally
		{
			node.InFlightLoad = null;
			source.SetResult(loaded);

			// A load that ends without children, because the provider answered nothing or the request was canceled or failed, still ends the
			// loading state that the first notification announced. A handler that throws while the request's own exception is on its way out
			// must not replace it, so that exception is the one the caller sees.
			if (!loaded && !isFailing)
				Changed?.Invoke(this, EventArgs.Empty);
			else if (!loaded)
				_ = CallbackContainment.TryRun(() => Changed?.Invoke(this, EventArgs.Empty), static _ => { });
		}

		return loaded;
	}

	private static void AddVisible(HierarchyNode node, List<HierarchyNode> rows)
	{
		rows.Add(node);

		if (!node.IsExpanded || node.Children is not { } children)
			return;

		foreach (HierarchyNode child in children)
			AddVisible(child, rows);
	}
}
