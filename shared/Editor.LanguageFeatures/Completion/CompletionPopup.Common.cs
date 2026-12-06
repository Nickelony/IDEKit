using System.Diagnostics.CodeAnalysis;
#if AVALONIA
using Avalonia;
using Avalonia.Controls;
using AvaloniaEdit;
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Text;
using Popup = Avalonia.Controls.Primitives.Popup;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;

#else
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.CodeCompletion;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Text;
using System.Windows;
using System.Windows.Controls;
using Popup = System.Windows.Controls.Primitives.Popup;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;

#endif // AVALONIA

/// <summary>
/// Shows the completion list in a popup under the line that holds the start of the text the chosen item replaces.
/// </summary>
/// <remarks>
/// <para>
/// The popup never takes the keyboard focus: the text area keeps it, so typing goes
/// on while the list is open. A host styles the list through <see cref="CompletionList"/>
/// from the <see cref="CompletionPresenterHooks.ConfigurePopup"/> hook. The popup closes once, and a closed popup
/// is not shown again.
/// </para>
/// <para>
/// The list lays each item out across its full width, so the description of a label-details item sits
/// at the right edge.
/// </para>
/// <para>
/// The
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/EditorLanguageFeaturesCompletionPopupGuide.md#the-completion-popup">language-features completion popup</see>
/// lists the keys the popup consumes and the rules that close it.
/// </para>
/// </remarks>
[SuppressMessage(
	"Design",
	"CA1001:Types that own disposable fields should be disposable",
	Justification = "Close ends the session the popup owns, and it is the one end of the popup's life, so the popup has no second end to dispose."
)]
public sealed partial class CompletionPopup
{
	private CompletionPopupSession? _session;
	private bool _isClosed;

	/// <summary>Raised once, on the text area's thread, when the popup closes, whether or not it was shown.</summary>
	public event EventHandler? Closed;

	/// <summary>The text area the popup completes in.</summary>
	public TextArea TextArea { get; }

	/// <summary>The list that holds the items.</summary>
	public CompletionList CompletionList { get; }

	/// <summary>The offset where the text that the chosen item replaces starts.</summary>
	/// <remarks>
	/// An edit before the offset moves it, and typing at the offset leaves it in front of the typed text.
	/// </remarks>
	public int StartOffset { get; internal set; }

	/// <summary>
	/// The offset where the text that the chosen item replaces ends; typing at the offset moves it past the typed text.
	/// </summary>
	public int EndOffset { get; internal set; }

	/// <summary>Whether the popup is shown.</summary>
	public bool IsOpen => Popup.IsOpen;

	/// <summary>The tooltip that shows the documentation of the selected item, to the right of the list.</summary>
	/// <remarks>
	/// The presenter writes the content, so a host styles the tooltip
	/// through <see cref="CompletionPresenterHooks.ConfigureTooltip"/> and reads it here.
	/// </remarks>
	public ToolTip Tooltip { get; }

	/// <summary>The popup that the toolkit shows, which a test reads for its placement.</summary>
	internal Popup Popup { get; }

	/// <summary>
	/// Shows the popup under the line of <see cref="StartOffset"/> and starts following the text area.
	/// </summary>
	/// <exception cref="InvalidOperationException">The popup was closed.</exception>
	internal void Show()
	{
		if (_isClosed)
			throw new InvalidOperationException("A completion popup that was closed cannot be shown again.");

		if (Popup.IsOpen)
			return;

		_session = new CompletionPopupSession(this);

		try
		{
			if (TryGetStartLine(out Point lineTop, out Point lineBottom))
				Anchor(lineTop, lineBottom);

			Popup.IsOpen = true;
		}
		catch
		{
			Close();
			throw;
		}
	}

	/// <summary>
	/// Closes the popup and its tooltip, and stops following the text area; a call on a closed popup does nothing.
	/// </summary>
	public void Close()
	{
		if (_isClosed)
			return;

		_isClosed = true;

		_session?.Dispose();
		_session = null;

		CloseEngine();

		Closed?.Invoke(this, EventArgs.Empty);
	}

	/// <summary>
	/// Moves the popup to the line of <see cref="StartOffset"/>, or closes it when the line scrolled out of view.
	/// </summary>
	internal void FollowStart()
	{
		if (_isClosed || !TryGetStartLine(out Point lineTop, out Point lineBottom))
			return;

		if (CompletionPopupPlacement.IsInView(lineTop, lineBottom, GetVisibleArea()))
		{
			Anchor(lineTop, lineBottom);
			MoveTooltipWithList();
		}
		else
		{
			Close();
		}
	}

	/// <summary>Anchors the popup to the line that holds the start of the replaced text.</summary>
	/// <param name="lineTop">The top of the line in the visual coordinates of the document.</param>
	/// <param name="lineBottom">The bottom of the line in the same coordinates.</param>
	private partial void Anchor(Point lineTop, Point lineBottom);

	/// <summary>
	/// Returns the area of the document that the text view shows, in the visual coordinates of the document.
	/// </summary>
	private partial Rect GetVisibleArea();

	/// <summary>Makes an open tooltip follow the list, which moved with its line.</summary>
	private partial void MoveTooltipWithList();

	/// <summary>Closes the tooltip and the toolkit popup, and releases what the popup holds.</summary>
	private partial void CloseEngine();

	private bool TryGetStartLine(out Point lineTop, out Point lineBottom)
	{
		lineTop = lineBottom = default;

		if (TextArea.Document is not TextDocument document)
			return false;

		// The caret position keeps the side of a wrapped line that the caret is on, which an offset alone cannot say.
		TextViewPosition position =
			StartOffset == TextArea.Caret.Offset
				? TextArea.Caret.Position
				: new TextViewPosition(document.GetLocation(document.ClampOffset(StartOffset)));

		TextView textView = TextArea.TextView;

		lineTop = textView.GetVisualPosition(position, VisualYPosition.LineTop);
		lineBottom = textView.GetVisualPosition(position, VisualYPosition.LineBottom);

		return true;
	}

	// The popup closes before the item completes, because the completion may push an input handler of its own, and closing afterwards would pop it.
	// A request that reaches a closed popup inserts nothing: the Avalonia list raises one for each of its two handlers of a double tap.
	private void HandleInsertionRequested(object? sender, EventArgs e)
	{
		if (_isClosed)
			return;

		Close();

		if (CompletionList.SelectedItem is { } item && TextArea.Document is { } document)
			item.Complete(TextArea, new AnchorSegment(document, StartOffset, EndOffset - StartOffset), e);
	}
}
