using System.Diagnostics.CodeAnalysis;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Markup;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.CodeCompletion;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;

/// <summary>Shows the completion list in a popup under the line that holds the start of the text the chosen item replaces.</summary>
/// <remarks>
/// <para>
/// The popup never takes the keyboard focus: the text area keeps it, so typing goes on while the list is open. A host styles the list
/// through <see cref="CompletionList"/> from the <see cref="CompletionPresenterHooks.ConfigureWindow"/> hook. The popup closes once, and a closed
/// popup is not shown again.
/// </para>
/// <para>
/// The list lays each item out across its full width, so the description of a label-details item sits at the right edge.
/// It draws in the system message font, not in the font of the text area. A host that wants another font sets it on <see cref="CompletionList"/>
/// in the hook, and the presenter sizes the popup to that font.
/// </para>
/// <para>
/// The <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/EditorLanguageFeaturesGuide.md#the-completion-popup">language-features guide</see>
/// lists the keys the popup consumes and the rules that close it.
/// </para>
/// </remarks>
[SuppressMessage(
	"Design",
	"CA1001:Types that own disposable fields should be disposable",
	Justification = "Close ends the session the popup owns, and it is the one end of the popup's life, so the popup has no second end to dispose."
)]
public sealed class CompletionPopup
{
	// A shift of the popup offset that a pixel never shows, so changing the offset makes the popup compute its position again.
	private const double RepositionNudge = 0.001;

	private CompletionPopupSession? _session;
	private bool _isClosed;
	private double _tooltipNudge = RepositionNudge;

	internal CompletionPopup(TextArea textArea)
	{
		TextArea = textArea;

		// A popup that is not open yet inherits nothing from its placement target, and an open one inherits the font of the text view, so the
		// list sets the system message font itself: the width measured before the show is then the width of the list that is drawn.
		CompletionList = new CompletionList
		{
			Focusable = false,
			FontFamily = SystemFonts.MessageFontFamily,
			FontSize = SystemFonts.MessageFontSize,
			FontStyle = SystemFonts.MessageFontStyle,
			FontWeight = SystemFonts.MessageFontWeight,
			FontStretch = FontStretches.Normal,
		};

		Frame = new Border { Child = CompletionList };

		// A style of this assembly never reaches a platform type by itself, so the frame and the tooltip take theirs by key.
		Frame.SetResourceReference(FrameworkElement.StyleProperty, LanguageFeaturesResourceKeys.CompletionPresenterWindowStyle);

		// The list builds its list box once the frame holds it.
		CompletionList.ListBox.Focusable = false;
		AutomationProperties.SetName(CompletionList.ListBox, CompletionWindowPresenter.ListAutomationName);

		// The template of the list lays an item out in a horizontal stack, which gives the content its natural width. The row spans the list
		// instead, so the description of an item sits at the right edge, and the item container lets the row take the width.
		CompletionList.ListBox.ItemTemplate = CreateRowTemplate();
		CompletionList.ListBox.ItemContainerStyle = CreateRowStyle(CompletionList.ListBox);

		// The popup holds no focus of its own, and the click handler of the presenter selects the clicked item, because an item that cannot
		// take the focus cannot select itself.
		Frame.PreviewGotKeyboardFocus += static (_, e) => e.Handled = true;

		CompletionList.InsertionRequested += HandleInsertionRequested;

		Tooltip = new ToolTip { PlacementTarget = Frame, Placement = PlacementMode.Right };
		Tooltip.SetResourceReference(FrameworkElement.StyleProperty, LanguageFeaturesResourceKeys.CompletionPresenterTooltipStyle);
		Tooltip.Closed += HandleTooltipClosed;

		Popup = new Popup
		{
			PlacementTarget = textArea.TextView,
			Placement = PlacementMode.Custom,
			CustomPopupPlacementCallback = Place,
			StaysOpen = true,
			Child = Frame,
		};

		StartOffset = EndOffset = textArea.Caret.Offset;
	}

	/// <summary>Raised once, when the popup closes, whether or not it was shown.</summary>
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

	/// <summary>The offset where the text that the chosen item replaces ends; typing at the offset moves it past the typed text.</summary>
	public int EndOffset { get; internal set; }

	/// <summary>Whether the popup is shown.</summary>
	public bool IsOpen => Popup.IsOpen;

	/// <summary>The border that draws the frame of the popup and holds the list.</summary>
	internal Border Frame { get; }

	/// <summary>The popup that the toolkit shows, which a test reads for its placement.</summary>
	internal Popup Popup { get; }

	/// <summary>The tooltip that shows the documentation of the selected item, to the right of the list.</summary>
	/// <remarks>
	/// The presenter writes the content, so a host styles the tooltip through <see cref="CompletionPresenterHooks.ConfigureTooltip"/> and reads
	/// it here.
	/// </remarks>
	public ToolTip Tooltip { get; }

	/// <summary>Shows the popup under the line of <see cref="StartOffset"/> and starts following the text area.</summary>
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
				Popup.PlacementRectangle = CompletionPopupPlacement.GetAnchor(lineTop, lineBottom, TextArea.TextView.ScrollOffset);

			Popup.IsOpen = true;
		}
		catch
		{
			Close();
			throw;
		}
	}

	/// <summary>Closes the popup and its tooltip, and stops following the text area; a call on a closed popup does nothing.</summary>
	public void Close()
	{
		if (_isClosed)
			return;

		_isClosed = true;

		_session?.Dispose();
		_session = null;

		Tooltip.IsOpen = false;
		Popup.IsOpen = false;

		// A popup without a parent registers with its placement target, which then holds it, so clearing the target releases that registration.
		Popup.PlacementTarget = null;

		Closed?.Invoke(this, EventArgs.Empty);
	}

	/// <summary>Moves the popup to the line of <see cref="StartOffset"/>, or closes it when the line scrolled out of view.</summary>
	internal void FollowStart()
	{
		if (_isClosed || !TryGetStartLine(out Point lineTop, out Point lineBottom))
			return;

		var scrollInfo = (IScrollInfo)TextArea.TextView;

		var visibleArea = new Rect(
			x: scrollInfo.HorizontalOffset,
			y: scrollInfo.VerticalOffset,
			width: scrollInfo.ViewportWidth,
			height: scrollInfo.ViewportHeight
		);

		if (CompletionPopupPlacement.IsInView(lineTop, lineBottom, visibleArea))
		{
			Popup.PlacementRectangle = CompletionPopupPlacement.GetAnchor(lineTop, lineBottom, TextArea.TextView.ScrollOffset);
			NudgeTooltip();
		}
		else
		{
			Close();
		}
	}

	/// <summary>Makes the open popup and tooltip place themselves again, for a window that moved without the line moving in its text view.</summary>
	internal void Reposition()
	{
		if (!Popup.IsOpen)
			return;

		Popup.HorizontalOffset = Popup.HorizontalOffset == 0.0 ? RepositionNudge : 0.0;
		NudgeTooltip();
	}

	// The tooltip places itself against the frame when it opens and when its offset changes, so a list that moved takes its open tooltip along by a
	// shift that a pixel never shows.
	private void NudgeTooltip()
	{
		if (!Tooltip.IsOpen)
			return;

		Tooltip.HorizontalOffset += _tooltipNudge;
		_tooltipNudge = -_tooltipNudge;
	}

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

	// The toolkit gives the sizes in device pixels, so the position is worked out in the pixels of the screen and handed back as an offset from
	// the top-left corner of the anchor.
	private CustomPopupPlacement[] Place(Size popupSize, Size targetSize, Point offset)
	{
		Rect anchorInView = Popup.PlacementRectangle;
		TextView textView = TextArea.TextView;

		if (anchorInView.IsEmpty || PresentationSource.FromVisual(textView) is null)
			return [new CustomPopupPlacement(new Point(0.0, targetSize.Height), PopupPrimaryAxis.None)];

		Point anchorCorner = textView.PointToScreen(anchorInView.TopLeft);
		Point corner = CompletionPopupPlacement.Place(new Rect(anchorCorner, targetSize), popupSize, MonitorInterop.GetWorkArea(anchorCorner));

		return [new CustomPopupPlacement(new Point(corner.X - anchorCorner.X, corner.Y - anchorCorner.Y), PopupPrimaryAxis.None)];
	}

	// The popup closes before the item completes, because the completion may push an input handler of its own, and closing afterwards would pop it.
	private void HandleInsertionRequested(object? sender, EventArgs e)
	{
		Close();

		if (CompletionList.SelectedItem is { } item && TextArea.Document is { } document)
			item.Complete(TextArea, new AnchorSegment(document, StartOffset, EndOffset - StartOffset), e);
	}

	// The image column keeps its width whether or not an item has an image, so the labels of a list line up.
	private static DataTemplate CreateRowTemplate()
	{
		return (DataTemplate)XamlReader.Parse(
			"""
			<DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
			  <Grid>
			    <Grid.ColumnDefinitions>
			      <ColumnDefinition Width="Auto"/>
			      <ColumnDefinition Width="*"/>
			    </Grid.ColumnDefinitions>
			    <Image Source="{Binding Image}" Width="16" Height="16" Margin="0,0,2,0"/>
			    <ContentPresenter Grid.Column="1" Content="{Binding Content}"/>
			  </Grid>
			</DataTemplate>
			"""
		);
	}

	// The row style builds on the item style that the list carries, which draws the selection, so only the alignment of the content changes.
	private static Style CreateRowStyle(ListBox listBox)
	{
		var style = new Style(typeof(ListBoxItem), listBox.ItemContainerStyle);

		style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));

		// An item is announced by its label, which is the text of the data of the item, not by the type of the data.
		style.Setters.Add(new Setter(AutomationProperties.NameProperty, new Binding(nameof(ICompletionData.Text))));

		return style;
	}

	// The tooltip animates when it closes, so its content is cleared once it has closed instead of with the close.
	private void HandleTooltipClosed(object sender, RoutedEventArgs e) => Tooltip.Content = null;
}
