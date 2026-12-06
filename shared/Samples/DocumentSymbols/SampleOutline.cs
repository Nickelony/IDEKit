using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;

namespace Nickelony.Samples;

/// <summary>
/// Shows the outline of one editor's document, which the shared document-symbol controller keeps current.
/// </summary>
/// <remarks>
/// The controller asks the provider once for the whole tree, after each edit settles, and the breadcrumbs and the sticky scroll read the same
/// answer, so the outline sends no request of its own. The filter narrows the tree on this side, so typing in the filter box sends no request
/// either.
/// </remarks>
internal sealed class SampleOutline : IDisposable
{
	private readonly DocumentSymbolController? _symbols;

	private string _filter = string.Empty;

	/// <param name="symbols">
	/// The controller that keeps the symbols of the document, or <see langword="null"/> when the document has no outline. The caller keeps it
	/// and disposes it.
	/// </param>
	internal SampleOutline(DocumentSymbolController? symbols)
	{
		_symbols = symbols;

		if (symbols is not null)
			symbols.Changed += HandleSymbolsChanged;
	}

	/// <summary>Raised on the UI thread after <see cref="Symbols"/> changed.</summary>
	internal event EventHandler? Changed;

	/// <summary>
	/// The symbols of the last answer whose names contain the filter, with the ancestors that lead to them.
	/// </summary>
	internal IReadOnlyList<DocumentSymbol> Symbols => DocumentSymbolFilter.FilterByName(_symbols?.Snapshot.Symbols ?? [], _filter);

	/// <summary>The text a symbol name must contain, ignoring case, to stay in <see cref="Symbols"/>.</summary>
	internal string Filter
	{
		get => _filter;
		set
		{
			_filter = value;
			Changed?.Invoke(this, EventArgs.Empty);
		}
	}

	/// <summary>Asks the controller for the symbols of the current text, and completes once the answer was published or dropped.</summary>
	internal Task RefreshAsync() => _symbols?.RefreshAsync() ?? Task.CompletedTask;

	public void Dispose()
	{
		if (_symbols is not null)
			_symbols.Changed -= HandleSymbolsChanged;
	}

	private void HandleSymbolsChanged(object? sender, EventArgs e) => Changed?.Invoke(this, EventArgs.Empty);
}
