using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Nickelony.CodeKit.LanguageFeatures.Controllers.SemanticTokens;
using Nickelony.CodeKit.LanguageFeatures.SemanticTokens;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using Nickelony.Toolkit.AsyncCoordination.Avalonia;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.SemanticTokens;

#else
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.Toolkit.AsyncCoordination.Wpf;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.SemanticTokens;

#endif // AVALONIA

/// <summary>
/// Colors the semantic tokens that a source publishes for one document in one text area, until it is disposed
/// or the text area replaces its document.
/// </summary>
/// <remarks>
/// <para>
/// A host creates it with <see cref="SemanticTokensControllerFactory.Create"/>. It serves the one document
/// whose URI it carries, so a text area that replaces its document retires it: it clears its tokens and stops listening
/// to the source, and the host creates a new one for the new document.
/// </para>
/// <para>
/// A set that the source computed for an earlier version of the text
/// is mapped through the typing since when the hooks give the controller the changes of the text, and is dropped
/// when they cannot map it. With a range request in the hooks, the controller asks for the lines on show first,
/// and the source refreshes the whole document after.
/// </para>
/// <para>
/// It runs on the text area's thread, and so does its disposal.
/// </para>
/// </remarks>
public sealed partial class SemanticTokensController : IDisposable
{
	[LoggerMessage(
		EventId = 1140,
		EventName = "SemanticTokensRangeRequestFailed",
		Level = LogLevel.Warning,
		Message = "The semantic tokens range request failed."
	)]
	private static partial void LogRangeRequestFailed(ILogger logger, Exception? exception);

	private readonly TextArea _textArea;
	private readonly UiDispatcher _dispatcher;
	private readonly SemanticTokensControllerHooks _hooks;
	private readonly SemanticTokensControllerOptions _options;
	private readonly ILogger _logger;
	private readonly DispatcherDebouncer? _rangeDebouncer;

	private IDisposable? _subscription;
	private TextDocument? _document;
	private CancellationTokenSource? _rangeRequest;

	// The lines asked for since the text last changed, so a redraw that shows the same lines of the same text asks for nothing.
	private TextRange? _requestedRange;

	private bool _isRetired;

	internal SemanticTokensController(
		TextArea textArea,
		DocumentUri documentUri,
		DocumentIdentityPolicy identityPolicy,
		ISemanticTokensSource source,
		ISemanticTokenStyleResolver styleResolver,
		SemanticTokensControllerHooks hooks,
		SemanticTokensControllerOptions options,
		ILogger? logger
	)
	{
		_textArea = textArea;
		_hooks = hooks;
		_options = options;
		_logger = logger ?? NullLogger.Instance;

		_dispatcher = UiDispatcher.From(textArea.Dispatcher);

		Colorizer = new SemanticTokensColorizer(textArea.TextView, styleResolver);

		textArea.TextView.LineTransformers.Add(Colorizer);
		textArea.DocumentChanged += HandleDocumentChanged;

		if (hooks.RequestRangeAsync is not null)
		{
			_rangeDebouncer = new DispatcherDebouncer(options.RangeDebounceDelay, _dispatcher);

			textArea.TextView.VisualLinesChanged += HandleViewChanged;
			Attach(textArea.Document);
		}

		try
		{
			// The first delivery colors the tokens that the source published before this editor opened the document.
			_subscription = source.Subscribe(documentUri, identityPolicy, dispatcher: _dispatcher, onChanged: HandleDelivered);
		}
		catch
		{
			Retire();
			throw;
		}

		// The lines on show are asked for once the dispatcher turn that follows the creation, which the first layout has usually finished.
		_rangeDebouncer?.Arm(RequestVisibleRange, TimeSpan.Zero);
	}

	/// <summary>The colorizer that paints the tokens.</summary>
	public SemanticTokensColorizer Colorizer { get; }

	/// <summary>
	/// Stops listening to the source, clears the tokens and removes the colorizer from the text view;
	/// a call on a retired controller does nothing.
	/// </summary>
	/// <exception cref="InvalidOperationException">The caller is not on the thread that owns the text area.</exception>
	public void Dispose() => Retire();

	private void HandleDocumentChanged(object? sender, EventArgs e) => Retire();

	private void HandleViewChanged(object? sender, EventArgs e) => _rangeDebouncer?.Arm(RequestVisibleRange);

	private void HandleTextChanged(object? sender, EventArgs e)
	{
		_requestedRange = null;
		_rangeDebouncer?.Arm(RequestVisibleRange);
	}

	private void HandleDelivered(IReadOnlyList<SemanticToken> tokens, long? version)
	{
		IReadOnlyList<SemanticToken> current = tokens;

		// A set that describes an earlier text is mapped to the text now. A source that numbers no text, or a host that gives no changes,
		// leaves the set to describe the text as it is.
		if (_hooks.Changes is { } changes && version is { } number)
		{
			long? since = _hooks.GetChangesVersion is { } versionOf ? versionOf(number) : number;

			int textLength = _textArea.Document?.TextLength ?? 0;

			if (
				since is not { } sinceVersion
				|| !SemanticTokenMapper.TryMap(
					tokens,
					version: sinceVersion,
					changes,
					textLength,
					maxChanges: _options.MaxMappedChanges,
					mapped: out current
				)
			)
			{
				return;
			}
		}

		Colorizer.SetTokens(current);
	}

	// A typed run and a scroll both restart the debounce delay, so the controller asks once, for the lines on show after the last of them. The
	// redraw that a pushed set causes raises the same view change, and it shows the lines that were asked for, so it asks for nothing.
	private void RequestVisibleRange()
	{
		if (_isRetired || _hooks.RequestRangeAsync is not { } requestRangeAsync || GetVisibleRange() is not { } range || range == _requestedRange)
			return;

		_requestedRange = range;

		_rangeRequest?.Cancel();
		_rangeRequest?.Dispose();

		var request = new CancellationTokenSource();
		_rangeRequest = request;

		_ = RequestRangeAsync(requestRangeAsync, range, request);
	}

	private async Task RequestRangeAsync(Func<TextRange, CancellationToken, Task> requestRangeAsync, TextRange range, CancellationTokenSource request)
	{
		try
		{
			await requestRangeAsync(range, request.Token).ConfigureAwait(true);
		}
		catch (OperationCanceledException) when (request.IsCancellationRequested) { }
		catch (Exception exception)
		{
			// The request has no caller to report to, and the refresh of the whole document covers what the range would have colored.
			LogRangeRequestFailed(_logger, exception);
		}
	}

	// The lines the text view built visual lines for are the lines on show, and a view that has not been laid out yet shows none.
	private TextRange? GetVisibleRange()
	{
		TextDocument? document = _textArea.Document;
		var textView = _textArea.TextView;

		if (document is null || !textView.VisualLinesValid || textView.VisualLines.Count == 0)
			return null;

		int firstLineNumber = textView.VisualLines[0].FirstDocumentLine.LineNumber;
		int lastLineNumber = textView.VisualLines[^1].LastDocumentLine.LineNumber;

		return TextRange.FromBounds(document.GetLineByNumber(firstLineNumber).Offset, document.GetLineByNumber(lastLineNumber).EndOffset);
	}

	private void Attach(TextDocument? document)
	{
		if (_document is not null)
			_document.TextChanged -= HandleTextChanged;

		_document = document;

		if (_document is not null)
			_document.TextChanged += HandleTextChanged;
	}

	private void Retire()
	{
		if (_isRetired)
			return;

		// A call from another thread is refused before it changes anything, so the controller can still retire on the right thread.
		_dispatcher.VerifyAccess();

		_isRetired = true;

		_textArea.DocumentChanged -= HandleDocumentChanged;
		_textArea.TextView.VisualLinesChanged -= HandleViewChanged;

		Attach(null);

		_rangeDebouncer?.Dispose();
		_rangeRequest?.Cancel();
		_rangeRequest?.Dispose();
		_rangeRequest = null;

		_subscription?.Dispose();
		_subscription = null;

		Colorizer.ClearTokens();
		_textArea.TextView.LineTransformers.Remove(Colorizer);
	}
}
