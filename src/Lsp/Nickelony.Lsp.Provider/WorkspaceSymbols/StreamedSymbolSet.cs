using Nickelony.CodeKit.LanguageFeatures.WorkspaceSymbols;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Collects the symbols that a server streams for one search and reports each batch to the host as it arrives.
/// </summary>
/// <remarks>
/// <para>
/// A search that reports nothing creates
/// it without a progress and subscribes to nothing. Otherwise, the search subscribes to the partial results of a token
/// that its request carries, and <see cref="Complete"/> ends the delivery, so a batch that arrives after the response
/// is dropped and the list the search returns matches what the host was told.
/// </para>
/// <para>
/// A batch is reported under the lock that appends it, so the host sees the batches in the order the server sent them.
/// </para>
/// </remarks>
internal sealed class StreamedSymbolSet(IProgress<IReadOnlyList<WorkspaceSymbol>>? progress) : IDisposable
{
	private readonly object _sync = new();
	private readonly List<WorkspaceSymbol> _symbols = [];

	private IDisposable? _subscription;
	private bool _isClosed;

	/// <summary>Subscribes to the partial results of a new token, when the search reports its batches.</summary>
	/// <param name="client">The client whose server streams.</param>
	/// <param name="handler">Receives each partial result.</param>
	/// <returns>
	/// The token for the request, or <see langword="null"/> when the search reports nothing or the client is disposed.
	/// </returns>
	internal string? Subscribe(ILanguageServerClient client, Action<WorkspaceSymbolResponse?> handler)
	{
		if (progress is null)
			return null;

		string token = $"workspace-symbols-{Guid.NewGuid():N}";

		try
		{
			_subscription = client.SubscribePartialResults(token, handler);
			return token;
		}
		catch (ObjectDisposedException)
		{
			// The request fails on the disposed client as it does without a token.
			return null;
		}
	}

	/// <summary>Adds the symbols of one partial result and reports them.</summary>
	/// <param name="batch">The symbols of the partial result.</param>
	internal void Add(IReadOnlyList<WorkspaceSymbol> batch)
	{
		if (batch.Count == 0)
			return;

		lock (_sync)
		{
			if (_isClosed)
				return;

			_symbols.AddRange(batch);
			progress?.Report(batch);
		}
	}

	/// <summary>Ends the delivery of partial results and returns every symbol of the search.</summary>
	/// <param name="answered">The symbols of the response of the request.</param>
	/// <returns>The symbols that were streamed, then the symbols of the response.</returns>
	internal IReadOnlyList<WorkspaceSymbol> Complete(IReadOnlyList<WorkspaceSymbol> answered)
	{
		lock (_sync)
		{
			_isClosed = true;
			return _symbols.Count == 0 ? answered : [.. _symbols, .. answered];
		}
	}

	/// <inheritdoc/>
	public void Dispose() => _subscription?.Dispose();
}
