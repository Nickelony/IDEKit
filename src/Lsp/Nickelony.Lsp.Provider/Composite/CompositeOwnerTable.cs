using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Nickelony.CodeKit.Text;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Remembers which member of a composite provider listed an item, so that a resolve, a run, an expansion or a color
/// presentation goes back to the server that knows it.
/// </summary>
/// <remarks>
/// <para>
/// An item is a class instance that a member listed, so the table keys it by reference and holds it weakly.
/// The colors are keyed by document and range instead, because a color is a value that a host hands back as its range.
/// </para>
/// <para>
/// A color request that finishes after its document closed, was renamed away, or after the table
/// was cleared writes nothing, so a closed document never keeps an entry.
/// </para>
/// </remarks>
internal sealed class CompositeOwnerTable
{
	private readonly ConditionalWeakTable<object, ILanguageServerFeatureProvider> _items = [];
	private readonly object _colorSync = new();
	private readonly Dictionary<DocumentUri, Dictionary<TextRange, ILanguageServerFeatureProvider>> _colorOwners = [];
	private readonly Dictionary<DocumentUri, List<ColorRequest>> _colorRequests = [];

	private bool _isCleared;

	/// <summary>Finds the member that listed an item.</summary>
	/// <param name="item">The item a member listed.</param>
	/// <param name="owner">Receives the member.</param>
	/// <returns><see langword="true"/> when a member listed the item; otherwise, <see langword="false"/>.</returns>
	internal bool TryGetOwner(object item, [NotNullWhen(true)] out ILanguageServerFeatureProvider? owner) => _items.TryGetValue(item, out owner);

	/// <summary>Remembers that a member listed an item.</summary>
	/// <param name="item">The item.</param>
	/// <param name="member">The member that listed it.</param>
	/// <remarks>
	/// A code action also takes its command and its children, because a host resolves and runs those separately.
	/// </remarks>
	internal void Own(object item, ILanguageServerFeatureProvider member)
	{
		_items.AddOrUpdate(item, member);

		if (item is not CodeAction action)
			return;

		if (action.Command is { } command)
			_items.AddOrUpdate(command, member);

		foreach (CodeAction child in action.Children)
			Own(child, member);
	}

	/// <summary>Remembers that a member listed each item.</summary>
	/// <param name="items">The items.</param>
	/// <param name="member">The member that listed them.</param>
	internal void OwnAll<TItem>(IEnumerable<TItem> items, ILanguageServerFeatureProvider member)
		where TItem : class
	{
		foreach (TItem item in items)
			Own(item, member);
	}

	/// <summary>
	/// Starts a color request of a document, which writes its owners only if the document stays open.
	/// </summary>
	/// <param name="documentUri">The document.</param>
	/// <returns>The request, which <see cref="CompleteColorRequest"/> ends.</returns>
	internal ColorRequest BeginColorRequest(DocumentUri documentUri)
	{
		var request = new ColorRequest(documentUri);

		lock (_colorSync)
		{
			if (!_colorRequests.TryGetValue(documentUri, out List<ColorRequest>? requests))
				_colorRequests[documentUri] = requests = [];

			requests.Add(request);
		}

		return request;
	}

	/// <summary>
	/// Ends a color request and stores its owners, unless the document closed or the table was cleared meanwhile.
	/// </summary>
	/// <param name="request">The request that <see cref="BeginColorRequest"/> returned.</param>
	/// <param name="owners">
	/// The member that listed the color of each range, or <see langword="null"/> for a request that did not finish.
	/// </param>
	internal void CompleteColorRequest(ColorRequest request, Dictionary<TextRange, ILanguageServerFeatureProvider>? owners)
	{
		lock (_colorSync)
		{
			if (_colorRequests.TryGetValue(request.DocumentUri, out List<ColorRequest>? requests) && requests.Remove(request) && requests.Count == 0)
				_ = _colorRequests.Remove(request.DocumentUri);

			if (owners is not null && !request.IsAbandoned && !_isCleared)
				_colorOwners[request.DocumentUri] = owners;
		}
	}

	/// <summary>Finds the member that listed the color of a range.</summary>
	/// <param name="documentUri">The document.</param>
	/// <param name="range">The range of the color.</param>
	/// <param name="owner">Receives the member.</param>
	/// <returns><see langword="true"/> when a member listed the color; otherwise, <see langword="false"/>.</returns>
	internal bool TryGetColorOwner(DocumentUri documentUri, TextRange range, [NotNullWhen(true)] out ILanguageServerFeatureProvider? owner)
	{
		lock (_colorSync)
		{
			if (_colorOwners.TryGetValue(documentUri, out Dictionary<TextRange, ILanguageServerFeatureProvider>? owners))
				return owners.TryGetValue(range, out owner);
		}

		owner = null;
		return false;
	}

	/// <summary>
	/// Forgets the colors of a document and abandons the color requests that are still running for it.
	/// </summary>
	/// <param name="documentUri">The document.</param>
	internal void ForgetDocument(DocumentUri documentUri)
	{
		lock (_colorSync)
		{
			_ = _colorOwners.Remove(documentUri);

			if (!_colorRequests.TryGetValue(documentUri, out List<ColorRequest>? requests))
				return;

			foreach (ColorRequest request in requests)
				request.Abandon();
		}
	}

	/// <summary>Forgets every color and abandons every running color request, as a disposed composite does.</summary>
	internal void Clear()
	{
		lock (_colorSync)
		{
			_isCleared = true;

			_colorOwners.Clear();

			foreach (List<ColorRequest> requests in _colorRequests.Values)
			{
				foreach (ColorRequest request in requests)
					request.Abandon();
			}
		}
	}

	/// <summary>One color request of a document that has not stored its owners yet.</summary>
	internal sealed class ColorRequest
	{
		private volatile bool _isAbandoned;

		/// <param name="documentUri">The document the request asks about.</param>
		internal ColorRequest(DocumentUri documentUri) => DocumentUri = documentUri;

		internal DocumentUri DocumentUri { get; }

		internal bool IsAbandoned => _isAbandoned;

		internal void Abandon() => _isAbandoned = true;
	}
}
