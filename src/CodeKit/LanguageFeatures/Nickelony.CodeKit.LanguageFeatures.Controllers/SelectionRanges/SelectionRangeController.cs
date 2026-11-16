using Nickelony.CodeKit.LanguageFeatures.SelectionRanges;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.SelectionRanges;

/// <summary>
/// Grows the selection of one editor one syntactic step at a time, and shrinks it back along the steps it grew.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="ExpandAsync"/> asks the provider for the chain of ranges that enclose the selection,
/// and it selects the first one that is larger than the selection. The chain is kept, so the next expansion
/// steps along it without another request, and <see cref="Shrink"/> restores the selection before each expansion,
/// one step back at a time.
/// </para>
/// <para>
/// The steps end when the user changes the selection, when an edit is reported through <see cref="HandleTextChanged"/>,
/// or when the document is replaced through <see cref="HandleDocumentReplaced"/>, because the kept chain
/// and selections describe a state the editor left. A step whose answer arrives after the text or the selection changed
/// selects nothing.
/// </para>
/// <para>
/// The controller serves one document,
/// as the
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/EditorLanguageFeaturesGuide.md#one-controller-per-document">language-features guide</see>
/// says, and every member runs on the thread that owns the editor.
/// </para>
/// </remarks>
public sealed class SelectionRangeController : IDisposable
{
	private readonly DocumentUri _documentUri;
	private readonly ISelectionRangeProvider _provider;
	private readonly Func<string> _getText;
	private readonly Func<TextRange> _getSelection;
	private readonly Action<TextRange> _setSelection;
	private readonly Stack<TextRange> _history = new();

	// The chain that the last expansion used and the selection it made, which a later step reuses while the selection is still that one.
	private IReadOnlyList<TextRange>? _chain;
	private TextRange? _applied;

	private readonly Action? _detach;

	private bool _isDocumentReplaced;
	private bool _isDisposed;

	/// <param name="documentUri">
	/// The document whose selection the controller grows: the URI that each request carries.
	/// </param>
	/// <param name="provider">The provider the controller asks.</param>
	/// <param name="hooks">The editor callbacks; the controller rejects a hook that is <see langword="null"/>.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentUri"/> or <paramref name="provider"/> is <see langword="null"/>, or a hook
	/// is <see langword="null"/>.
	/// </exception>
	public SelectionRangeController(DocumentUri documentUri, ISelectionRangeProvider provider, SelectionRangeControllerHooks hooks)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(provider);
		ArgumentNullException.ThrowIfNull(hooks);
		ArgumentNullException.ThrowIfNull(hooks.GetText);
		ArgumentNullException.ThrowIfNull(hooks.GetSelection);
		ArgumentNullException.ThrowIfNull(hooks.SetSelection);

		_documentUri = documentUri;
		_provider = provider;
		_getText = hooks.GetText;
		_getSelection = hooks.GetSelection;
		_setSelection = hooks.SetSelection;
		_detach = hooks.Detach;
	}

	/// <summary>Whether <see cref="Shrink"/> can restore a selection.</summary>
	public bool CanShrink => _applied is { } applied && _history.Count > 0 && _getSelection() == applied;

	/// <summary>Selects the smallest enclosing range that is larger than the selection.</summary>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns><see langword="true"/> when the selection grew; otherwise, <see langword="false"/>.</returns>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
	/// <remarks>
	/// The method returns <see langword="false"/> when the provider has no range that holds the selection,
	/// when the selection is the outermost range, when the text or the selection changed while the provider worked,
	/// and when the controller was disposed or its document replaced meanwhile. A fault of the provider reaches
	/// the caller.
	/// </remarks>
	public async Task<bool> ExpandAsync(CancellationToken cancellationToken = default)
	{
		if (_isDocumentReplaced || _isDisposed)
			return false;

		TextRange selection = _getSelection();

		IReadOnlyList<TextRange> chain;

		if (_applied == selection && _chain is not null)
		{
			chain = _chain;
		}
		else
		{
			Reset();

			string text = _getText();

			if (!selection.FitsWithin(text.Length))
				return false;

			chain = await _provider
				.GetSelectionRangesAsync(new SelectionRangeRequest(_documentUri, text, selection.Offset), cancellationToken)
				.ConfigureAwait(true);

			if (_isDocumentReplaced || _isDisposed || !string.Equals(_getText(), text, StringComparison.Ordinal) || _getSelection() != selection)
				return false;
		}

		TextRange? next = chain.Select(range => (TextRange?)range).FirstOrDefault(range => range is { } candidate && IsLarger(candidate, selection));

		if (next is not { } target)
			return false;

		_chain = chain;
		_history.Push(selection);
		_applied = target;
		_setSelection(target);

		return true;
	}

	/// <summary>Restores the selection before the last expansion.</summary>
	/// <returns><see langword="true"/> when the selection shrank; otherwise, <see langword="false"/>.</returns>
	/// <remarks>
	/// The method returns <see langword="false"/> and ends the steps when the selection differs
	/// from the one the controller made.
	/// </remarks>
	public bool Shrink()
	{
		if (!CanShrink)
		{
			Reset();
			return false;
		}

		TextRange previous = _history.Pop();

		_applied = previous;
		_setSelection(previous);

		if (_history.Count == 0)
			Reset();

		return true;
	}

	/// <summary>Ends the steps and calls <see cref="SelectionRangeControllerHooks.Detach"/>.</summary>
	/// <remarks>
	/// No hook other than <see cref="SelectionRangeControllerHooks.Detach"/> runs after disposal, and the method
	/// is idempotent.
	/// </remarks>
	public void Dispose()
	{
		if (_isDisposed)
			return;

		_isDisposed = true;
		Reset();
		_detach?.Invoke();
	}

	/// <summary>Reports an edit of the document, which ends the steps.</summary>
	public void HandleTextChanged() => Reset();

	/// <summary>Reports that the editor shows another document, which retires the controller.</summary>
	/// <remarks>
	/// The controller serves one document URI, so once the editor shows another document, it ends the steps and selects
	/// nothing more.
	/// </remarks>
	public void HandleDocumentReplaced()
	{
		_isDocumentReplaced = true;
		Reset();
	}

	private static bool IsLarger(TextRange candidate, TextRange selection) =>
		candidate.Offset <= selection.Offset && candidate.EndOffset >= selection.EndOffset && candidate != selection;

	private void Reset()
	{
		_history.Clear();

		_chain = null;
		_applied = null;
	}
}
