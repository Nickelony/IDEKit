using Nickelony.CodeKit.LanguageFeatures.Controllers.Hover;
using Nickelony.CodeKit.LanguageFeatures.Hover;
using Nickelony.Toolkit.AsyncCoordination.Threading;
#if AVALONIA
using Avalonia;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using Nickelony.Toolkit.AsyncCoordination.Avalonia;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Hover;

#else
using System.Windows;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.Toolkit.AsyncCoordination.Wpf;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Hover;

#endif // AVALONIA

/// <summary>
/// Tracks the pointer over a text area and resolves it to a document offset for a <see cref="HoverController"/>.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// The source listens to handled events too, so a child that consumes a pointer move cannot leave a stale
/// position behind.
/// </description>
/// </item>
/// <item>
/// <description>
/// It stores the position and not the offset, because a scroll or an edit between two reads moves the offset
/// under a pointer that did not move.
/// </description>
/// </item>
/// <item><description>Until the first move, and after the pointer left, it reports no offset.</description></item>
/// <item>
/// <description>
/// With a rest delay, a move rearms a debouncer that asks for a hover once the pointer rests. The pointer leaving
/// asks at once, which finds no offset and hides the tooltip.
/// </description>
/// </item>
/// <item>
/// <description>
/// A scroll of the text view under a resting pointer rearms the debouncer as a move does, because the pointer
/// then addresses other text.
/// </description>
/// </item>
/// <item>
/// <description>
/// While a pointer button is down, the source reports no offset and asks for no hover, because the pointer is
/// selecting or pressing and not reading. A press cancels the pending request and asks the controller once, which finds
/// no offset and hides the tooltip and supersedes a request in flight. The hover returns with the next move after the
/// release.
/// </description>
/// </item>
/// <item>
/// <description>
/// A move to the position the pointer already holds, and a scroll event that leaves the offset
/// where it was, rearm nothing. A platform reports such a move when a window under a resting pointer appears or closes,
/// as a hover popup that typing hid does, and a rearm would bring the hidden hover back.
/// </description>
/// </item>
/// </list>
/// </remarks>
internal sealed class HoverPointerSource : IHoverPointerSource
{
	private readonly IDisposable _subscription;
	private readonly IDisposable _pressSubscription;
	private readonly TextArea _textArea;
	private readonly Func<Point, int?> _getOffsetOverText;
	private readonly UiDispatcher? _dispatcher;
	private readonly DispatcherDebouncer? _rest;
	private readonly Action? _requestHover;

	// How long the pointer rests before a hover is requested, or null for none; the host can change it while the source lives.
	private TimeSpan? _restDelay;

	// The latest pointer position over the text area in its coordinate space, or null when the pointer left it or has not moved over it yet.
	// The pointer events write it and the controller reads it on the text area's thread; Dispose clears it on whichever thread disposes the
	// controller.
	private Point? _pointerPosition;

	// Whether a pointer button is down since the last release, capture loss or exit.
	private bool _isButtonDown;

	// The document whose changes the version counts, which follows each document that replaces the text area's document.
	private TextDocument? _document;

	// The scroll offset the last scroll event reported, so an event that moved nothing rearms nothing.
	private Vector _scrollOffset;

	/// <param name="textArea">The text area whose pointer the source tracks.</param>
	/// <param name="getOffsetOverText">
	/// Maps a text-area point to a document offset, or to <see langword="null"/> when it has no document position.
	/// The source calls it on every read, so a test replaces it rather than placing a real pointer over rendered text.
	/// </param>
	/// <param name="restDelay">
	/// How long the pointer rests before <paramref name="requestHover"/> runs, or <see langword="null"/> to never run it
	/// until the host assigns <see cref="RestDelay"/>.
	/// </param>
	/// <param name="requestHover">
	/// Asks the controller for a hover, or <see langword="null"/> when the host asks itself.
	/// </param>
	internal HoverPointerSource(TextArea textArea, Func<Point, int?> getOffsetOverText, TimeSpan? restDelay = null, Action? requestHover = null)
	{
		_getOffsetOverText = getOffsetOverText;
		_textArea = textArea;

		_restDelay = restDelay;

		// A source that was given a way to request hovers keeps its timer even while the delay is null, because the host can assign one later.
		if (requestHover is not null)
		{
			_dispatcher = UiDispatcher.From(textArea.Dispatcher);
			_rest = new DispatcherDebouncer(restDelay ?? TimeSpan.Zero, _dispatcher);
			_requestHover = requestHover;
			_scrollOffset = textArea.TextView.ScrollOffset;
			textArea.TextView.ScrollOffsetChanged += HandleScrolled;
		}

		_subscription = HoverSeam.SubscribePointer(textArea, HandleMoved, HandleLeft);
		_pressSubscription = HoverSeam.SubscribePress(textArea, HandlePressed, HandleReleased);

		_document = textArea.Document;

		if (_document is not null)
			_document.TextChanged += HandleDocumentTextChanged;

		textArea.DocumentChanged += HandleTextAreaDocumentChanged;
		textArea.Caret.PositionChanged += HandleCaretMoved;
	}

	/// <summary>
	/// A counter that every change of the text area's text, every document that replaces the text area's document,
	/// and every move of its caret advances.
	/// </summary>
	/// <remarks>
	/// <see cref="HoverControllerFactory"/> passes it as the controller's context version
	/// when the host supplies none, so a hover whose text or caret changed while it was in flight shows nothing, as Visual
	/// Studio Code cancels the hover on a key.
	/// </remarks>
	internal int ContextVersion { get; private set; }

	/// <inheritdoc/>
	public TimeSpan? RestDelay
	{
		get => _restDelay;
		set
		{
			_restDelay = value;

			// A source with no delay asks for nothing, so a wait that is armed ends with the delay.
			if (value is null)
				_rest?.Cancel();
		}
	}

	/// <inheritdoc/>
	public int? GetHoveredOffset() => _pointerPosition is { } pointerPosition && !_isButtonDown ? _getOffsetOverText(pointerPosition) : null;

	/// <inheritdoc/>
	public void Dispose()
	{
		_pointerPosition = null;

		_subscription.Dispose();
		_pressSubscription.Dispose();

		if (_requestHover is not null)
			_textArea.TextView.ScrollOffsetChanged -= HandleScrolled;

		_textArea.DocumentChanged -= HandleTextAreaDocumentChanged;
		_textArea.Caret.PositionChanged -= HandleCaretMoved;

		if (_document is not null)
			_document.TextChanged -= HandleDocumentTextChanged;

		// The debouncer's timer belongs to the text area's thread, which the controller may not be disposed on.
		if (_rest is not null && _dispatcher is not null)
		{
			if (_dispatcher.CheckAccess())
				_rest.Dispose();
			else
				_dispatcher.Post(_rest.Dispose);
		}
	}

	private void HandleMoved(Point position, bool isButtonDown)
	{
		// A move that reports no pressed button ends a press whose release this text area never saw, such as one that another element captured.
		_isButtonDown = isButtonDown;

		if (_pointerPosition == position)
			return;

		_pointerPosition = position;

		ArmRest();
	}

	private void HandlePressed()
	{
		_isButtonDown = true;

		_rest?.Cancel();
		RequestHoverNow();
	}

	private void HandleReleased() => _isButtonDown = false;

	private void HandleScrolled(object? sender, EventArgs e)
	{
		Vector scrollOffset = _textArea.TextView.ScrollOffset;

		if (scrollOffset == _scrollOffset)
			return;

		_scrollOffset = scrollOffset;

		if (_pointerPosition is not null)
			ArmRest();
	}

	private void HandleLeft()
	{
		_pointerPosition = null;
		_isButtonDown = false;

		_rest?.Cancel();
		RequestHoverNow();
	}

	// A move or a scroll under a resting pointer restarts the wait, unless a button is down or the host asks for no hover on its own.
	private void ArmRest()
	{
		if (_requestHover is not null && _restDelay is { } delay && !_isButtonDown)
			_rest?.Arm(_requestHover, delay);
	}

	// A press or a leave asks at once, which finds no offset and hides the tooltip, unless the host asks for no hover on its own.
	private void RequestHoverNow()
	{
		if (_restDelay is not null)
			_requestHover?.Invoke();
	}

	private void HandleDocumentTextChanged(object? sender, EventArgs e) => ContextVersion++;

	private void HandleCaretMoved(object? sender, EventArgs e) => ContextVersion++;

	private void HandleTextAreaDocumentChanged(object? sender, EventArgs e)
	{
		if (_document is not null)
			_document.TextChanged -= HandleDocumentTextChanged;

		_document = _textArea.Document;

		if (_document is not null)
			_document.TextChanged += HandleDocumentTextChanged;

		ContextVersion++;
	}
}
