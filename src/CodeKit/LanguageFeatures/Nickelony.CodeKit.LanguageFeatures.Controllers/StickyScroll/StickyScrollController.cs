using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentSymbols;
using Nickelony.Toolkit.AsyncCoordination.Callbacks;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.StickyScroll;

/// <summary>
/// Pins the header lines of the scopes that a view is inside, from the symbols
/// that a <see cref="DocumentSymbolController"/> keeps.
/// </summary>
/// <remarks>
/// <para>
/// The host reports the first visible line through <see cref="HandleViewportChanged"/>, and the controller recomputes the headers after each new
/// answer of the symbol controller. The headers are the lines that the scopes around the first line below the pinned rows start on, as the
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/EditorLanguageFeaturesNavigationGuide.md#sticky-scroll">language-features navigation guide</see> says. The controller calls <see cref="StickyScrollControllerHooks.ShowHeaders"/>
/// only when the headers changed, so scrolling within one scope shows nothing new.
/// </para>
/// <para>
/// The lines of an answer address the text it was asked about, so between an edit and the answer to it the headers are those of the older text.
/// </para>
/// <para>
/// The controller has no dispatcher and no thread check. It runs a hook on the thread that constructs it, that calls
/// <see cref="HandleViewportChanged"/>, <see cref="Pick"/> or <see cref="Dispose"/>, or that raises
/// <see cref="DocumentSymbolController.Changed"/>, which is the dispatcher thread when the symbol controller is used as
/// documented. A host therefore uses the controller from that thread.
/// </para>
/// </remarks>
public sealed partial class StickyScrollController : IDisposable
{
	[LoggerMessage(
		EventId = 1090,
		EventName = "StickyScrollHostCallbackFailed",
		Level = LogLevel.Warning,
		Message = "A sticky-scroll host callback failed."
	)]
	private static partial void LogHostCallbackFailed(ILogger logger, Exception? exception);

	private readonly DocumentSymbolController _symbols;
	private readonly Action<IReadOnlyList<StickyScrollHeader>> _showHeaders;
	private readonly Action<int> _scrollToLineIndex;
	private readonly Action? _detach;
	private readonly int _maxLines;
	private readonly ILogger _logger;

	private IReadOnlyList<StickyScrollHeader> _headers = [];
	private int _firstVisibleLineIndex;
	private bool _isDisposed;

	/// <param name="symbols">
	/// The controller whose symbols the headers come from; the caller keeps it and disposes it.
	/// </param>
	/// <param name="hooks">The host callbacks; the hook group documents which members are required.</param>
	/// <param name="options">The controller options, or <see langword="null"/> to use the defaults.</param>
	/// <param name="logger">An optional logger for hook failures.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="symbols"/> or a required hook is <see langword="null"/>.
	/// </exception>
	public StickyScrollController(
		DocumentSymbolController symbols,
		StickyScrollControllerHooks hooks,
		StickyScrollControllerOptions? options = null,
		ILogger? logger = null
	)
	{
		ArgumentNullException.ThrowIfNull(symbols);
		ArgumentNullException.ThrowIfNull(hooks.ShowHeaders);
		ArgumentNullException.ThrowIfNull(hooks.ScrollToLineIndex);

		_symbols = symbols;
		_showHeaders = hooks.ShowHeaders;
		_scrollToLineIndex = hooks.ScrollToLineIndex;
		_detach = hooks.Detach;
		_maxLines = (options ?? StickyScrollControllerOptions.Default).MaxLines;
		_logger = logger ?? NullLogger.Instance;

		_symbols.Changed += HandleSymbolsChanged;

		Update();
	}

	/// <summary>Reports the first visible line of the view, which recomputes the headers.</summary>
	/// <param name="firstVisibleLineIndex">The zero-based first line of the view, before a header covers it.</param>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="firstVisibleLineIndex"/> is negative.</exception>
	/// <remarks>
	/// A call after disposal does nothing.
	/// </remarks>
	public void HandleViewportChanged(int firstVisibleLineIndex)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(firstVisibleLineIndex);

		if (_isDisposed)
			return;

		_firstVisibleLineIndex = firstVisibleLineIndex;

		Update();
	}

	/// <summary>
	/// Asks the host to scroll so that a pinned header sits right below the headers of the scopes around it.
	/// </summary>
	/// <param name="header">
	/// The header to reveal, one that <see cref="StickyScrollControllerHooks.ShowHeaders"/> showed last.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the header is one of the shown headers and the hook was called;
	/// <see langword="false"/> otherwise.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="header"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// A call after disposal returns <see langword="false"/>.
	/// </remarks>
	public bool Pick(StickyScrollHeader header)
	{
		ArgumentNullException.ThrowIfNull(header);

		int index = _isDisposed ? -1 : IndexOf(header);

		if (index < 0)
			return false;

		// The headers of the scopes around it stay pinned after the scroll, so it lands below them.
		int lineIndex = Math.Max(0, header.LineIndex - index);

		CallbackContainment.TryRun(() => _scrollToLineIndex(lineIndex), ReportHostCallbackFault);

		return true;
	}

	/// <summary>
	/// Stops following the symbols and calls <see cref="StickyScrollControllerHooks.Detach"/>;
	/// the method is idempotent.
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

	private int IndexOf(StickyScrollHeader header)
	{
		for (int i = 0; i < _headers.Count; i++)
		{
			if (_headers[i] == header)
				return i;
		}

		return -1;
	}

	private void Update()
	{
		IReadOnlyList<StickyScrollHeader> headers = StickyScrollPlanner.Plan(_symbols.Snapshot, _firstVisibleLineIndex, _maxLines);

		if (_headers.SequenceEqual(headers))
			return;

		_headers = headers;

		CallbackContainment.TryRun(() => _showHeaders(headers), ReportHostCallbackFault);
	}

	private void ReportHostCallbackFault(Exception exception) => LogHostCallbackFailed(_logger, exception);
}
