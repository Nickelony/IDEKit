using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.AsyncCoordination.Callbacks;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Breadcrumbs;

/// <summary>
/// Shows the symbol path of the caret, from the symbols that a <see cref="DocumentSymbolController"/> keeps,
/// and moves the caret to a picked symbol.
/// </summary>
/// <remarks>
/// <para>
/// The path is the chain of nested symbols that contains the caret, as <see cref="DocumentSymbolPath.Find"/> defines it. The host reports each
/// caret move through <see cref="HandleCaretMoved"/>, and the controller recomputes the path after each new answer of the symbol controller.
/// It calls <see cref="BreadcrumbsControllerHooks.ShowSegments"/> only when the chain of symbols changed, so a caret that moves within one
/// symbol shows nothing new.
/// </para>
/// <para>
/// The offsets of an answer address the text it was asked about, so between an edit and the answer to it the path is that of the older text,
/// and <see cref="Pick"/> refuses to move the caret.
/// </para>
/// <para>
/// The controller has no dispatcher and no thread check. It runs a hook on the thread that constructs it, that calls
/// <see cref="HandleCaretMoved"/>, <see cref="Pick"/> or <see cref="Dispose"/>, or that raises
/// <see cref="DocumentSymbolController.Changed"/>, which is the dispatcher thread when the symbol controller is used as
/// documented. A host therefore uses the controller from that thread.
/// </para>
/// </remarks>
public sealed partial class BreadcrumbsController : IDisposable
{
	[LoggerMessage(
		EventId = 1080,
		EventName = "BreadcrumbsHostCallbackFailed",
		Level = LogLevel.Warning,
		Message = "A breadcrumbs host callback failed."
	)]
	private static partial void LogHostCallbackFailed(ILogger logger, Exception? exception);

	private readonly DocumentSymbolController _symbols;
	private readonly Action<IReadOnlyList<DocumentSymbolPathSegment>> _showSegments;
	private readonly Action<TextRange> _moveCaretTo;
	private readonly Action? _detach;
	private readonly ILogger _logger;

	private IReadOnlyList<DocumentSymbolPathSegment> _path = [];
	private int _caretOffset;
	private bool _isDisposed;

	/// <param name="symbols">
	/// The controller whose symbols the path is found in; the caller keeps it and disposes it.
	/// </param>
	/// <param name="hooks">The host callbacks; the hook group documents which members are required.</param>
	/// <param name="logger">An optional logger for hook failures.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="symbols"/> or a required hook is <see langword="null"/>.
	/// </exception>
	public BreadcrumbsController(DocumentSymbolController symbols, BreadcrumbsControllerHooks hooks, ILogger? logger = null)
	{
		ArgumentNullException.ThrowIfNull(symbols);
		ArgumentNullException.ThrowIfNull(hooks.ShowSegments);
		ArgumentNullException.ThrowIfNull(hooks.MoveCaretTo);

		_symbols = symbols;
		_showSegments = hooks.ShowSegments;
		_moveCaretTo = hooks.MoveCaretTo;
		_detach = hooks.Detach;
		_logger = logger ?? NullLogger.Instance;

		_symbols.Changed += HandleSymbolsChanged;

		Update();
	}

	/// <summary>Reports the offset of the caret, which recomputes the path.</summary>
	/// <param name="caretOffset">The zero-based offset of the caret in the text of the document.</param>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="caretOffset"/> is negative.</exception>
	/// <remarks>
	/// A call after disposal does nothing.
	/// </remarks>
	public void HandleCaretMoved(int caretOffset)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(caretOffset);

		if (_isDisposed)
			return;

		_caretOffset = caretOffset;

		Update();
	}

	/// <summary>Asks the host to move the caret to a symbol that a segment offered.</summary>
	/// <param name="symbol">The symbol to move to, such as a sibling of a segment.</param>
	/// <returns>
	/// <see langword="true"/> when the symbol has a range, the symbols are not older than the text,
	/// and the hook was called; <see langword="false"/> otherwise.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="symbol"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// A call before the first answer, or between an edit and the answer to it, returns <see langword="false"/>,
	/// because the offsets of the symbols address text that is gone. A call after disposal
	/// returns <see langword="false"/>.
	/// </remarks>
	public bool Pick(DocumentSymbol symbol)
	{
		ArgumentNullException.ThrowIfNull(symbol);

		if (_isDisposed || !_symbols.IsSnapshotCurrent || (symbol.SelectionRange ?? symbol.Range) is not { } target)
			return false;

		CallbackContainment.TryRun(() => _moveCaretTo(target), ReportHostCallbackFault);

		return true;
	}

	/// <summary>
	/// Stops following the symbols and calls <see cref="BreadcrumbsControllerHooks.Detach"/>; the method is idempotent.
	/// </summary>
	public void Dispose()
	{
		if (_isDisposed)
			return;

		_isDisposed = true;
		_symbols.Changed -= HandleSymbolsChanged;

		if (_detach is { } detach)
			CallbackContainment.TryRun(detach, ReportHostCallbackFault);
	}

	private void HandleSymbolsChanged(object? sender, EventArgs e) => Update();

	private void Update()
	{
		IReadOnlyList<DocumentSymbolPathSegment> path = DocumentSymbolPath.Find(_symbols.Snapshot.Symbols, _caretOffset);

		if (IsSamePath(_path, path))
			return;

		_path = path;

		CallbackContainment.TryRun(() => _showSegments(path), ReportHostCallbackFault);
	}

	// The chain compares by symbol, because the siblings of a segment follow from its symbol.
	private static bool IsSamePath(IReadOnlyList<DocumentSymbolPathSegment> left, IReadOnlyList<DocumentSymbolPathSegment> right)
	{
		if (left.Count != right.Count)
			return false;

		for (int i = 0; i < left.Count; i++)
		{
			if (!ReferenceEquals(left[i].Symbol, right[i].Symbol))
				return false;
		}

		return true;
	}

	private void ReportHostCallbackFault(Exception exception) => LogHostCallbackFailed(_logger, exception);
}
