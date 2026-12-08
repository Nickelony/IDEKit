#if AVALONIA
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;
using Brush = Avalonia.Media.IBrush;
using PopupContent = Avalonia.Controls.Control;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia;

#else
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Rendering;
using Brush = System.Windows.Media.Brush;
using PopupContent = System.Windows.UIElement;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf;

#endif // AVALONIA

/// <summary>
/// Shows the content of one feature in a framed popup below a document offset of a text area,
/// and closes it by the rules every feature popup shares.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// The popup closes on its own on Esc, when the text area loses keyboard focus, when its window deactivates,
/// when the text area replaces its document, and when the toolkit closes it.
/// </description>
/// </item>
/// <item>
/// <description>
/// The <see cref="FeaturePopupDismissalKinds"/> that the presenter is created with adds the events that close it for one
/// feature: a change of the text, a caret move, a scroll and a press of a pointer button elsewhere in the text area.
/// </description>
/// </item>
/// <item>
/// <description>
/// Each such close raises <see cref="Dismissed"/>, and <see cref="Hide"/> raises nothing. The close handlers
/// are subscribed only while the popup is open.
/// </description>
/// </item>
/// <item>
/// <description>
/// One popup serves every show, so a show while the popup is open replaces its content and its anchor at once.
/// </description>
/// </item>
/// <item>
/// <description>
/// The anchor is a text anchor, so it follows an edit before it, and the popup moves with the text
/// when the view scrolls, unless it closes on a scroll.
/// </description>
/// </item>
/// <item>
/// <description>
/// A show while the text area's window is inactive, or while the text area
/// has no document, hides the popup instead, because a topmost popup of an inactive window would cover the application
/// in the foreground.
/// </description>
/// </item>
/// <item>
/// <description>
/// The popup refuses keyboard focus, because it closes when the text area loses it, so a focusable element of the content,
/// such as a link, works by pointer and a press on it keeps the popup open.
/// </description>
/// </item>
/// <item><description>The presenter must be used on the text area's thread.</description></item>
/// </list>
/// </remarks>
internal sealed class FeaturePopupPresenter : IDisposable
{
	// The height of a pointer arrow, in device-independent units, which a popup anchored at the pointer leaves clear.
	private const double PointerHeight = 20;

	private readonly TextArea _textArea;
	private readonly FeaturePopupDismissalKinds _dismissedBy;
	private readonly Func<bool>? _readsPointerOver;

	private IDisposable? _closing;
	private IDisposable? _pointerPress;
	private TextDocument? _document;
	private TextAnchor? _anchor;
	private Rect? _placement;
	private Vector _scrollOffset;
	private bool _isDisposed;

	/// <param name="textArea">The text area the popup is placed against and whose events close it.</param>
	/// <param name="dismissedBy">
	/// The events that close the popup besides the ones every popup closes on. A hover closes on all of them, because
	/// the text it describes moved or the pointer left it, and a signature closes on a press only, because its call
	/// goes on while the caret and the text change.
	/// </param>
	/// <param name="readsPointerOver">
	/// Replaces the engine's answer to whether the pointer is over the frame, which a test uses
	/// because it has no pointer to put there, or <see langword="null"/> to ask the engine.
	/// </param>
	internal FeaturePopupPresenter(TextArea textArea, FeaturePopupDismissalKinds dismissedBy, Func<bool>? readsPointerOver = null)
	{
		_textArea = textArea;
		_dismissedBy = dismissedBy;
		_readsPointerOver = readsPointerOver;

		Popup = PopupSeam.CreatePopup(textArea, Chrome);

		// A popup the toolkit closes by itself counts as a close on its own.
		Popup.Closed += (_, _) => Close(raiseDismissed: true);

#if AVALONIA
		Chrome.PointerEntered += (_, _) => PointerOverChanged?.Invoke(this, EventArgs.Empty);
		Chrome.PointerExited += (_, _) => PointerOverChanged?.Invoke(this, EventArgs.Empty);

		// The popup closes when the text area loses the keyboard focus, so a press on focusable content of the popup, such as a link or a code
		// block, would close it before the release. The popup refuses the focus instead, and its content works by pointer.
		Chrome.AddHandler(InputElement.GettingFocusEvent, static (_, e) => e.TryCancel());
#else
		Chrome.MouseEnter += (_, _) => PointerOverChanged?.Invoke(this, EventArgs.Empty);
		Chrome.MouseLeave += (_, _) => PointerOverChanged?.Invoke(this, EventArgs.Empty);

		// The popup closes when the text area loses the keyboard focus, so a press on focusable content of the popup, such as a link or a code
		// block, would close it before the release. The popup refuses the focus instead, and its content works by pointer.
		Chrome.PreviewGotKeyboardFocus += (_, e) => e.Handled = true;
#endif // AVALONIA
	}

	/// <summary>Raised when the popup closed on its own, and not through <see cref="Hide"/>.</summary>
	internal event EventHandler? Dismissed;

	/// <summary>Raised when the pointer enters or leaves the popup.</summary>
	internal event EventHandler? PointerOverChanged;

	/// <summary>Whether the popup is open, from the show that opened it until it closes.</summary>
	internal bool IsOpen { get; private set; }

	/// <summary>Whether the presenter holds a subscription to the presses of the text area, which a test reads after a close.</summary>
	internal bool IsListeningToPresses => _pointerPress is not null;

	/// <summary>Whether the pointer is over the frame of the popup.</summary>
#if AVALONIA
	internal bool IsPointerOver => _readsPointerOver?.Invoke() ?? Chrome.IsPointerOver;
#else
	internal bool IsPointerOver => _readsPointerOver?.Invoke() ?? Chrome.IsMouseOver;
#endif // AVALONIA

	/// <summary>
	/// The point below the line that the popup is placed at, in the coordinate space of the text area,
	/// or <see langword="null"/> while it is closed.
	/// </summary>
	/// <remarks>
	/// A menu that replaces the popup opens here, so it takes the place of the content it replaces.
	/// </remarks>
	internal Point? Origin => _placement?.BottomLeft;

	/// <summary>The toolkit popup, which a test reads for its placement and its logical parent.</summary>
	internal Popup Popup { get; }

	/// <summary>The frame of the popup, which a test reads for its theme and its content.</summary>
	internal FeaturePopupChrome Chrome { get; } = new();

	/// <summary>
	/// Reports whether a show would open or update the popup, so a caller builds content only for a show
	/// that can succeed.
	/// </summary>
	/// <returns>
	/// <see langword="false"/> when the presenter is disposed, the text area has no document,
	/// or its window is inactive; otherwise, <see langword="true"/>.
	/// </returns>
	internal bool CanShow() => !_isDisposed && _textArea.Document is not null && !PopupSeam.IsWindowInactive(_textArea);

	/// <summary>Shows the content below the line of a document offset, which is clamped to the document.</summary>
	/// <returns>
	/// <see langword="true"/> when the popup shows the content;
	/// <see langword="false"/> when <see cref="CanShow"/> refused, which hides the popup, or when the toolkit refused
	/// to open it.
	/// </returns>
	internal bool Show(PopupContent content, int anchorOffset) => Show(content, anchorOffset, pointerAnchor: null);

	/// <summary>
	/// Shows the content under a point of the text area, such as the pointer, which the popup does not follow
	/// when the view scrolls.
	/// </summary>
	/// <param name="content">The content to show.</param>
	/// <param name="pointerAnchor">The point in the coordinates of the text area.</param>
	/// <returns>The same result as <see cref="Show(PopupContent, int)"/>.</returns>
	internal bool Show(PopupContent content, Point pointerAnchor) => Show(content, anchorOffset: null, pointerAnchor);

	private bool Show(PopupContent content, int? anchorOffset, Point? pointerAnchor)
	{
		if (!CanShow())
		{
			Hide();
			return false;
		}

		TextDocument document = _textArea.Document!;

		Chrome.Content = content;
		_scrollOffset = _textArea.TextView.ScrollOffset;
		_anchor = anchorOffset is { } offset ? document.CreateAnchor(Math.Clamp(offset, 0, document.TextLength)) : null;

		// An edit that removes the text around the anchor moves it to the edit instead of deleting it, so the placement read on a scroll
		// never reads a deleted anchor, whose offset throws.
		if (_anchor is not null)
			_anchor.SurviveDeletion = true;

		_placement = _anchor is { } anchor ? AnchorBelow(document, anchor.Offset) : AnchorBelow(pointerAnchor ?? default);

		PopupSeam.SetAnchor(Popup, _placement.Value);

		if (IsOpen)
			return true;

		// The popup opens before the presenter counts it open, so a toolkit that refuses to open it, and raises Closed while it does,
		// reports no dismissal of a popup that never showed.
		Popup.IsOpen = true;

		if (!Popup.IsOpen)
		{
			Chrome.Content = null;
			_anchor = null;

			return false;
		}

		IsOpen = true;

		_closing = PopupSeam.SubscribeClosing(_textArea, CloseOnItsOwn);
		_document = document;

		_textArea.DocumentChanged += HandleDocumentReplaced;
		_textArea.TextView.ScrollOffsetChanged += HandleScrolled;

		if (_dismissedBy.HasFlag(FeaturePopupDismissalKinds.TextChange))
			document.TextChanged += HandleTextChanged;

		if (_dismissedBy.HasFlag(FeaturePopupDismissalKinds.CaretMove))
			_textArea.Caret.PositionChanged += HandleCaretMoved;

		if (_dismissedBy.HasFlag(FeaturePopupDismissalKinds.PointerPress))
			_pointerPress = PopupSeam.SubscribePointerPress(_textArea, CloseOnItsOwn);

		return true;
	}

	/// <summary>
	/// Closes the popup without raising <see cref="Dismissed"/>; a call while it is closed does nothing.
	/// </summary>
	internal void Hide() => Close(raiseDismissed: false);

	/// <inheritdoc/>
	public void Dispose()
	{
		if (_isDisposed)
			return;

		Hide();
		_isDisposed = true;
		PopupSeam.ReleasePopup(Popup);
	}

	private void CloseOnItsOwn() => Close(raiseDismissed: true);

	private void Close(bool raiseDismissed)
	{
		if (!IsOpen)
			return;

		// The state is cleared before the toolkit closes the popup, because the close raises the popup's Closed event, which then finds it
		// closed and raises nothing a second time.
		IsOpen = false;
		_closing?.Dispose();
		_closing = null;

		_textArea.DocumentChanged -= HandleDocumentReplaced;
		_textArea.TextView.ScrollOffsetChanged -= HandleScrolled;
		_textArea.Caret.PositionChanged -= HandleCaretMoved;

		_pointerPress?.Dispose();
		_pointerPress = null;

		if (_document is not null)
			_document.TextChanged -= HandleTextChanged;

		_document = null;
		_anchor = null;
		_placement = null;

		Popup.IsOpen = false;
		Chrome.Content = null;

		if (raiseDismissed)
			Dismissed?.Invoke(this, EventArgs.Empty);
	}

	private void HandleDocumentReplaced(object? sender, EventArgs e) => CloseOnItsOwn();

	private void HandleTextChanged(object? sender, EventArgs e) => CloseOnItsOwn();

	private void HandleCaretMoved(object? sender, EventArgs e) => CloseOnItsOwn();

	private void HandleScrolled(object? sender, EventArgs e)
	{
		if (_dismissedBy.HasFlag(FeaturePopupDismissalKinds.Scroll))
		{
			// The view raises the event for a layout that left its offset where it was, which is no scroll.
			if (_textArea.TextView.ScrollOffset != _scrollOffset)
				CloseOnItsOwn();

			return;
		}

		if (IsOpen && _anchor is not null && _textArea.Document is { } document)
		{
			_placement = AnchorBelow(document, _anchor.Offset);
			PopupSeam.SetAnchor(Popup, _placement.Value);
		}
	}

	// The pointer keeps its own height clear, so the popup opens under the arrow and not over it.
	private static Rect AnchorBelow(Point pointer) => new(pointer, new Size(1, PointerHeight));

	private Rect AnchorBelow(TextDocument document, int offset)
	{
		TextView textView = _textArea.TextView;
		var position = new TextViewPosition(document.GetLocation(Math.Clamp(offset, 0, document.TextLength)));
		Point visual = textView.GetVisualPosition(position, VisualYPosition.LineBottom) - textView.ScrollOffset;

#if AVALONIA
		Point anchor = textView.TranslatePoint(visual, _textArea) ?? visual;
#else
		Point anchor = textView.TranslatePoint(visual, _textArea);
#endif

		return new Rect(anchor, new Size(1, 1));
	}
}
