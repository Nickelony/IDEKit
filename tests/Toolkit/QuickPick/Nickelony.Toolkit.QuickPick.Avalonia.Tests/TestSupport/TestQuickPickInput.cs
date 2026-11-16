using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Primitives.PopupPositioning;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace Nickelony.Toolkit.QuickPick.Avalonia.Tests;

/// <summary>
/// Raises the key and pointer events that drive a quick-pick window, and reads what its rows drew, the way Avalonia
/// raises and builds them.
/// </summary>
internal static class TestQuickPickInput
{
	/// <summary>The tag the marker template puts on the element it draws.</summary>
	public const string MarkerTag = "custom-row";

	/// <summary>Raises the tunneled press of a key on the input.</summary>
	/// <param name="input">The input that receives the key.</param>
	/// <param name="key">The key to press.</param>
	/// <param name="isControlHeld">Whether Ctrl is held down while the key is pressed.</param>
	/// <returns>Whether a handler took the key.</returns>
	public static bool PressKey(TextBox input, Key key, bool isControlHeld = false)
	{
		var e = new KeyEventArgs
		{
			RoutedEvent = InputElement.KeyDownEvent,
			Key = key,
			KeyModifiers = isControlHeld ? KeyModifiers.Control : KeyModifiers.None,
		};

		input.RaiseEvent(e);
		return e.Handled;
	}

	/// <summary>Raises a press and a release of the left button over a row of the list.</summary>
	/// <param name="list">The list that holds the row.</param>
	/// <param name="rowIndex">The index of the row.</param>
	/// <param name="modifiers">The modifiers held down for the click.</param>
	public static void ClickRow(ListBox list, int rowIndex, KeyModifiers modifiers = KeyModifiers.None)
	{
		Control container = list.ContainerFromIndex(rowIndex) ?? throw new InvalidOperationException("The row is not realized.");
		var pointer = new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, isPrimary: true);
		TopLevel root = TopLevel.GetTopLevel(list) ?? throw new InvalidOperationException("The list is not shown.");

		var pressed = new PointerPressedEventArgs(
			source: container,
			pointer,
			rootVisual: root,
			rootVisualPosition: default,
			timestamp: 0UL,
			properties: new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed),
			modifiers: KeyModifiers.None
		);

		var released = new PointerReleasedEventArgs(
			source: container,
			pointer,
			rootVisual: root,
			rootVisualPosition: default,
			timestamp: 0UL,
			properties: new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased),
			modifiers,
			initialPressMouseButton: MouseButton.Left
		);

		container.RaiseEvent(pressed);
		container.RaiseEvent(released);
	}

	/// <summary>
	/// Lays out an element and everything below it, which realizes the containers of a list and applies
	/// their templates.
	/// </summary>
	public static void UpdateLayout(Control element) => element.UpdateLayout();

	/// <summary>Gives the color of a solid brush.</summary>
	public static Color ColorOf(IBrush? brush) => ((ISolidColorBrush)brush!).Color;

	/// <summary>
	/// Gives the background that the presenter of a row container draws, which is the active color while the row
	/// is active.
	/// </summary>
	public static Color ActiveBackgroundOf(Control container) =>
		ColorOf(TestHost.FindVisualDescendants<ContentPresenter>(container).First(presenter => presenter.Name == "RowPresenter").Background);

	/// <summary>Gives the laid-out width of an element.</summary>
	public static double WidthOf(Control element) => element.Bounds.Width;

	/// <summary>
	/// Lays out an element and everything below it; a shown element is measured and arranged by its window.
	/// </summary>
	public static void LayOut(Control element) => element.UpdateLayout();

	/// <summary>Gives the opacity of the first text block of a row that draws the text.</summary>
	public static double OpacityOfText(Control container, string text) =>
		TestHost.FindVisualDescendants<TextBlock>(container).First(textBlock => TextOf(textBlock) == text).Opacity;

	/// <summary>Gives the opacity of the panel that holds the default row of an item.</summary>
	public static double RowOpacityOf(Control container) => TestHost.FindVisualDescendants<DockPanel>(container).First().Opacity;

	/// <summary>
	/// Counts the row containers the list realized, which is fewer than its rows when it virtualizes.
	/// </summary>
	public static int RealizedRowCount(ListBox list) => TestHost.FindVisualDescendants<ListBoxItem>(list).Count();

	/// <summary>Gives the container of a row, which exists while the row is realized.</summary>
	public static Control ContainerOf(ListBox list, int rowIndex) =>
		list.ContainerFromIndex(rowIndex) ?? throw new InvalidOperationException("The row is not realized.");

	/// <summary>Creates a template whose rows draw a border carrying <see cref="MarkerTag"/>.</summary>
	public static IDataTemplate CreateMarkerTemplate() => new FuncDataTemplate<QuickPickRowModel>((_, _) => new Border { Tag = MarkerTag });

	/// <summary>Reports whether a row container holds a row that a marker template drew.</summary>
	public static bool IsMarkerRow(Control container) =>
		TestHost.FindVisualDescendants<Border>(container).Any(border => Equals(border.Tag, MarkerTag));

	/// <summary>Gives the least height of the panel that the default row of an item draws.</summary>
	public static double RowMinHeightOf(Control container) => TestHost.FindVisualDescendants<DockPanel>(container).First().MinHeight;

	/// <summary>Gives the texts of the runs that a row draws bold, in order.</summary>
	public static IReadOnlyList<string> BoldTextsOf(Control container)
	{
		return
		[
			.. TestHost
				.FindVisualDescendants<TextBlock>(container)
				.SelectMany(textBlock => textBlock.Inlines?.OfType<Run>() ?? [])
				.Where(run => run.FontWeight == FontWeight.Bold)
				.Select(run => run.Text ?? string.Empty),
		];
	}

	/// <summary>Gives the texts of the text blocks that a row draws, in order.</summary>
	public static IReadOnlyList<string> TextsOf(Control container) => [.. TestHost.FindVisualDescendants<TextBlock>(container).Select(TextOf)];

	/// <summary>Gives the texts of the text blocks that a row draws struck through, in order.</summary>
	public static IReadOnlyList<string> StruckThroughTextsOf(Control container)
	{
		return
		[
			.. TestHost.FindVisualDescendants<TextBlock>(container).Where(textBlock => textBlock.TextDecorations is { Count: > 0 }).Select(TextOf),
		];
	}

	/// <summary>Gives the text that a text block draws, whether it holds a text or runs.</summary>
	private static string TextOf(TextBlock textBlock) =>
		textBlock.Inlines is { Count: > 0 } inlines ? string.Concat(inlines.OfType<Run>().Select(run => run.Text)) : textBlock.Text ?? string.Empty;

	/// <summary>
	/// Gives the images that a row shows; the default template keeps the image of a row without an icon in the tree
	/// and hides it.
	/// </summary>
	public static IReadOnlyList<IImage?> ImagesOf(Control container) =>
		[.. TestHost.FindVisualDescendants<Image>(container).Where(image => image.IsVisible).Select(image => image.Source)];

	/// <summary>Creates an image to return from the icon hook.</summary>
	public static IImage CreateImage() => new DrawingImage();

	/// <summary>Gives the name that the automation peer of an element reports to a screen reader.</summary>
	public static string AutomationNameOf(Control element) => ControlAutomationPeer.CreatePeerForElement(element).GetName();

	/// <summary>Reports whether an element holds the keyboard focus.</summary>
	public static bool IsFocused(InputElement element) => element.IsFocused;

	/// <summary>
	/// Reports whether an element takes part in the layout, which the presenter decides by showing or hiding it.
	/// </summary>
	public static bool IsShown(Control element) => element.IsVisible;

	/// <summary>Measures where the frame of the open window sits against the host, as the screen shows it.</summary>
	/// <param name="frame">The frame that draws the window.</param>
	/// <param name="host">The element the window is placed against.</param>
	/// <returns>The gap above the frame, and the gaps left and right of it, in device-independent units.</returns>
	public static (double Top, double Left, double Right) MeasureGaps(Control frame, Control host)
	{
		double scale = TopLevel.GetTopLevel(host)!.RenderScaling;

		PixelPoint hostTopLeft = host.PointToScreen(new Point(0.0, 0.0));
		PixelPoint hostTopRight = host.PointToScreen(new Point(host.Bounds.Width, 0.0));
		PixelPoint frameTopLeft = frame.PointToScreen(new Point(0.0, 0.0));
		PixelPoint frameTopRight = frame.PointToScreen(new Point(frame.Bounds.Width, 0.0));

		return ((frameTopLeft.Y - hostTopLeft.Y) / scale, (frameTopLeft.X - hostTopLeft.X) / scale, (hostTopRight.X - frameTopRight.X) / scale);
	}
}
