using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Markup;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.CodeCompletion;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Rendering;
using Condition = System.Windows.Condition;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;

public sealed partial class CompletionPopup
{
	// A shift of the popup offset that a pixel never shows, so changing the offset makes the popup compute its position again.
	private const double RepositionNudge = 0.001;

	private double _tooltipNudge = RepositionNudge;

	/// <summary>Creates a popup that reads the cursor of the desktop through <paramref name="cursor"/>.</summary>
	/// <param name="textArea">The text area the popup completes in.</param>
	/// <param name="cursor">The call that reads the cursor of the desktop.</param>
	internal CompletionPopup(TextArea textArea, CursorPrimitives cursor)
		: this(textArea) => Cursor = cursor;

	internal CompletionPopup(TextArea textArea)
	{
		TextArea = textArea;

		// A popup that is not open yet inherits nothing from its placement target, and an open one inherits the view's font, so the list sets
		// the system message font. The width measured before the show matches the drawn list. A host that wants another font sets it on the list
		// in the window hook, and the presenter sizes the popup to it.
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
		Frame.SetResourceReference(FrameworkElement.StyleProperty, LanguageFeaturesResourceKeys.CompletionPresenterPopupStyle);

		// The list builds its list box once the frame holds it.
		CompletionList.ListBox.Focusable = false;
		AutomationProperties.SetName(CompletionList.ListBox, CompletionPopupPresenter.ListAutomationName);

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

	/// <summary>The call that reads the cursor of the desktop for the tooltip.</summary>
	internal CursorPrimitives Cursor { get; } = CursorPrimitives.Default;

	/// <summary>The border that draws the frame of the popup and holds the list.</summary>
	internal Border Frame { get; }

	/// <summary>Whether the tooltip is shown.</summary>
	internal bool IsTooltipOpen
	{
		get => Tooltip.IsOpen;
		set => Tooltip.IsOpen = value;
	}

	/// <summary>Places the tooltip against the list.</summary>
	/// <param name="placement">The side of the list that the tooltip is placed on.</param>
	/// <param name="horizontalOffset">The horizontal offset between the list and the tooltip.</param>
	internal void PlaceTooltip(PlacementMode placement, double horizontalOffset)
	{
		Tooltip.PlacementTarget = CompletionList.ListBox;
		Tooltip.Placement = placement;
		Tooltip.HorizontalOffset = horizontalOffset;
	}

	/// <summary>
	/// Makes the open popup and tooltip place themselves again, for a window that moved without the line moving
	/// in its text view.
	/// </summary>
	internal void Reposition()
	{
		if (!Popup.IsOpen)
			return;

		Popup.HorizontalOffset = Popup.HorizontalOffset == 0.0 ? RepositionNudge : 0.0;
		NudgeTooltip();
	}

	private partial void Anchor(Point lineTop, Point lineBottom) =>
		Popup.PlacementRectangle = CompletionPopupPlacement.GetAnchor(lineTop, lineBottom, TextArea.TextView.ScrollOffset);

	private partial Rect GetVisibleArea()
	{
		var scrollInfo = (IScrollInfo)TextArea.TextView;

		return new Rect(
			x: scrollInfo.HorizontalOffset,
			y: scrollInfo.VerticalOffset,
			width: scrollInfo.ViewportWidth,
			height: scrollInfo.ViewportHeight
		);
	}

	private partial void MoveTooltipWithList() => NudgeTooltip();

	private partial void CloseEngine()
	{
		Tooltip.IsOpen = false;
		Popup.IsOpen = false;

		// A popup without a parent registers with its placement target, which then holds it, so clearing the target releases that registration.
		Popup.PlacementTarget = null;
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

	// The toolkit gives the sizes in device pixels, so the position is worked out in the pixels of the screen and handed back as an offset from
	// the top-left corner of the anchor.
	private CustomPopupPlacement[] Place(Size popupSize, Size targetSize, Point offset)
	{
		Rect anchorInView = Popup.PlacementRectangle;
		TextView textView = TextArea.TextView;

		if (anchorInView.IsEmpty || PresentationSource.FromVisual(textView) is null)
			return [new CustomPopupPlacement(new Point(0.0, targetSize.Height), PopupPrimaryAxis.None)];

		Point anchorCorner = textView.PointToScreen(anchorInView.TopLeft);
		Point corner = CompletionPopupPlacement.Place(new Rect(anchorCorner, targetSize), popupSize, MonitorInterop.GetWorkingArea(anchorCorner));

		return [new CustomPopupPlacement(new Point(corner.X - anchorCorner.X, corner.Y - anchorCorner.Y), PopupPrimaryAxis.None)];
	}

	// The image column keeps its width whether or not an item has an image, so the labels of a list line up.
	private static DataTemplate CreateRowTemplate()
	{
		return (DataTemplate)
			XamlReader.Parse(
				"""
				<DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
				              xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
				              xmlns:sys="clr-namespace:System;assembly=System.Runtime">
				  <Grid>
				    <Grid.Resources>
				      <DataTemplate DataType="{x:Type sys:String}">
				        <TextBlock Text="{Binding}" Style="{x:Null}"/>
				      </DataTemplate>
				    </Grid.Resources>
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

		// An item is announced by its label and its kind, which the data of the item names, not by the type of the data.
		style.Setters.Add(new Setter(AutomationProperties.NameProperty, new Binding { Converter = AccessibleNameConverter.Instance }));

		// The row under the pointer takes the hover key, unless it is selected, which the item style of the list draws.
		var hover = new MultiTrigger();

		hover.Conditions.Add(new Condition(UIElement.IsMouseOverProperty, true));
		hover.Conditions.Add(new Condition(ListBoxItem.IsSelectedProperty, false));
		hover.Setters.Add(
			new Setter(Control.BackgroundProperty, new DynamicResourceExtension(LanguageFeaturesResourceKeys.CompletionPresenterRowBackgroundHover))
		);

		style.Triggers.Add(hover);

		return style;
	}

	// Names the row of an item for assistive technology.
	private sealed class AccessibleNameConverter : IValueConverter
	{
		internal static AccessibleNameConverter Instance { get; } = new();

		object? IValueConverter.Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
		{
			return value switch
			{
				CompletionItemAdapter adapter => adapter.AccessibleName,
				ICompletionData data => data.Text,
				_ => null,
			};
		}

		object IValueConverter.ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
			throw new NotSupportedException();
	}

	// The tooltip animates when it closes, so its content is cleared once it has closed instead of with the close.
	private void HandleTooltipClosed(object sender, RoutedEventArgs e) => Tooltip.Content = null;
}
