using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Threading;
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;

public sealed partial class CompletionPopup
{
	// A shift of the tooltip offset that a pixel never shows, so changing the offset makes the tooltip popup compute its position again.
	private const double RepositionNudge = 0.001;

	// The pseudo-class that the theme of the package selects to draw the hover key on a row, set while the key has a value.
	private const string RowHoverPseudoClass = ":row-hover";

	private readonly Popup _tooltipPopup;

	private double _tooltipNudge = RepositionNudge;

	internal CompletionPopup(TextArea textArea)
	{
		TextArea = textArea;

		// The list inserts on a double tap, like the list of the WPF engine does on a double click. A single click is the presenter's option.
		CompletionList = new CompletionList { CompletionAcceptAction = CompletionAcceptAction.DoubleTapped, Focusable = false };

		// The list draws the frame of the popup, so the style class of the theme goes on it.
		CompletionList.Classes.Add(LanguageFeaturesResourceKeys.CompletionPresenterPopupStyleClass);

		// The key of the row hover has no value in the theme, because a style that reads a key with no value would set no brush over the hover of
		// the platform theme. The list says whether a host gave the key a value, once it is in the tree, when its theme variant changes and when
		// its resources change, such as a host that swaps resource dictionaries to change the theme.
		CompletionList.AttachedToVisualTree += (_, _) => UpdateRowHoverPseudoClass();
		CompletionList.ActualThemeVariantChanged += (_, _) => UpdateRowHoverPseudoClass();
		CompletionList.ResourcesChanged += (_, _) => UpdateRowHoverPseudoClass();

		// Neither popup asks for the overlay layer: each is a window of its own where the platform has popup windows, so it can leave the window
		// of the editor, and an overlay popup where the platform has only overlays, such as a single view.
		Popup = PopupSeam.CreatePopup(textArea, CompletionList);

		// The list builds its list box once the popup holds it in the logical tree.
		ListBox listBox = CompletionList.ListBox;

		AutomationProperties.SetName(listBox, CompletionPopupPresenter.ListAutomationName);

		listBox.ContainerPrepared += static (sender, e) =>
		{
			// The popup holds no focus of its own, and the click handler of the presenter selects the clicked item, because an item that cannot
			// take the focus cannot select itself.
			e.Container.Focusable = false;

			// An item is announced by its label and its kind, which the data of the item names, not by the type of the data.
			if (sender is ListBox items && e.Index >= 0 && e.Index < items.ItemCount && items.Items[e.Index] is ICompletionData item)
				AutomationProperties.SetName(e.Container, item is CompletionItemAdapter adapter ? adapter.AccessibleName : item.Text);
		};

		// The template of the list lays an item out in a horizontal stack, which gives the content its natural width. The row spans the list
		// instead, so the description of an item sits at the right edge.
		listBox.ItemTemplate = new FuncDataTemplate<ICompletionData>(build: static (_, _) => CreateRow());

		CompletionList.InsertionRequested += HandleInsertionRequested;

		// A toolkit that closes the popup by itself, such as one whose text area left the tree, ends the popup like Close does.
		Popup.Closed += HandlePopupClosed;

		Tooltip = new ToolTip();
		Tooltip.Classes.Add(LanguageFeaturesResourceKeys.CompletionPresenterTooltipStyleClass);

		// The tooltip is a popup placed against the list, so that the popup window of the list hosts it as a nested window of its own.
		_tooltipPopup = new Popup { IsLightDismissEnabled = false, Child = Tooltip };

		// A popup outside the logical tree takes no control themes, so the tooltip hangs below the list like the list hangs below the text area.
		((ISetLogicalParent)_tooltipPopup).SetParent(CompletionList);

		_tooltipPopup.Opened += HandleTooltipOpened;
		_tooltipPopup.Closed += HandleTooltipClosed;

		StartOffset = EndOffset = textArea.Caret.Offset;
	}

	/// <summary>Whether the tooltip is shown.</summary>
	internal bool IsTooltipOpen
	{
		get => _tooltipPopup.IsOpen;
		set
		{
			_tooltipPopup.IsOpen = value;

			if (value)
				MoveTooltipWithList();
		}
	}

	/// <summary>Places the tooltip against the list.</summary>
	/// <param name="placement">The side of the list that the tooltip is placed on.</param>
	/// <param name="horizontalOffset">The horizontal offset between the list and the tooltip.</param>
	internal void PlaceTooltip(PlacementMode placement, double horizontalOffset)
	{
		_tooltipPopup.PlacementTarget = CompletionList.ListBox;
		_tooltipPopup.Placement = placement;
		_tooltipPopup.HorizontalOffset = horizontalOffset;
	}

	private partial void Anchor(Point lineTop, Point lineBottom)
	{
		TextView textView = TextArea.TextView;
		Rect anchor = CompletionPopupPlacement.GetAnchor(lineTop, lineBottom, textView.ScrollOffset);

		// The text area is the placement target, and the anchor is in the coordinates of the text view.
		Point origin = textView.TranslatePoint(anchor.TopLeft, TextArea) ?? anchor.TopLeft;

		PopupSeam.SetAnchor(Popup, new Rect(origin, anchor.Size));
	}

	private partial Rect GetVisibleArea()
	{
		ILogicalScrollable scrollInfo = TextArea.TextView;
		return new Rect(x: scrollInfo.Offset.X, y: scrollInfo.Offset.Y, width: scrollInfo.Viewport.Width, height: scrollInfo.Viewport.Height);
	}

	// The tooltip is a popup of its own, and it places itself against the list when its offset changes. The list takes its new place with the next layout
	// pass, so the shift that makes the tooltip place itself again waits for that pass.
	private partial void MoveTooltipWithList() => TextArea.Dispatcher.Post(NudgeTooltip, DispatcherPriority.Background);

	private void NudgeTooltip()
	{
		if (!_tooltipPopup.IsOpen)
			return;

		_tooltipPopup.HorizontalOffset += _tooltipNudge;
		_tooltipNudge = -_tooltipNudge;
	}

	private partial void CloseEngine()
	{
		_tooltipPopup.IsOpen = false;
		Popup.IsOpen = false;

		// A popup that the logical tree still holds keeps its placement target, so the close releases both.
		PopupSeam.ReleasePopup(_tooltipPopup);
		PopupSeam.ReleasePopup(Popup);
	}

	// The image column keeps its width whether or not an item has an image, so the labels of a list line up.
	private static Grid CreateRow()
	{
		var image = new Image
		{
			Width = 16,
			Height = 16,
			Margin = new Thickness(left: 0, top: 0, right: 2, bottom: 0),
		};

		var content = new ContentControl { HorizontalContentAlignment = HorizontalAlignment.Stretch };

		// The text of an item without a row element is the label itself. Its text block follows the item like the text blocks of a row element do,
		// rather than taking the foreground of the control theme of the content control or of a host style.
		content.DataTemplates.Add(new FuncDataTemplate<string>(static (label, _) => CompletionItemAdapter.FollowRow(new TextBlock { Text = label })));

		image.Bind(Image.SourceProperty, new Binding(nameof(ICompletionData.Image)));
		content.Bind(ContentControl.ContentProperty, new Binding(nameof(ICompletionData.Content)));

		var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };

		Grid.SetColumn(content, 1);

		row.Children.Add(image);
		row.Children.Add(content);

		return row;
	}

	private void HandlePopupClosed(object? sender, EventArgs e) => Close();

	private void UpdateRowHoverPseudoClass() =>
		((IPseudoClasses)CompletionList.Classes).Set(
			RowHoverPseudoClass,
			CompletionList.TryFindResource(LanguageFeaturesResourceKeys.CompletionPresenterRowBackgroundHover, CompletionList.ActualThemeVariant, out _)
		);

	// The theme of a tooltip fades it in under the open pseudo-class, which only the tooltip service of the toolkit sets, so the popup sets it too.
	private void HandleTooltipOpened(object? sender, EventArgs e) => ((IPseudoClasses)Tooltip.Classes).Set(":open", true);

	// The tooltip clears its content once it has closed, so the next selection starts from an empty tooltip.
	private void HandleTooltipClosed(object? sender, EventArgs e)
	{
		((IPseudoClasses)Tooltip.Classes).Set(":open", false);
		Tooltip.Content = null;
	}
}
