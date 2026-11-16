using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace Nickelony.Toolkit.QuickPick.Wpf.Tests;

/// <summary>
/// Raises the key and pointer events that drive a quick-pick window, and reads what its rows drew, the way WPF raises
/// and builds them.
/// </summary>
internal static class TestQuickPickInput
{
	// A keyboard that reports the Ctrl key as down, because the modifiers of the real keyboard are not a test's to press.
	private sealed class ControlHeldKeyboardDevice : KeyboardDevice
	{
		public ControlHeldKeyboardDevice()
			: base(InputManager.Current) { }

		protected override KeyStates GetKeyStatesFromSystem(Key key) => key is Key.LeftCtrl ? KeyStates.Down : KeyStates.None;
	}

	/// <summary>The tag the marker template puts on the element it draws.</summary>
	public const string MarkerTag = "custom-row";

	/// <summary>Raises the previewed press of a key on the input.</summary>
	/// <param name="input">The input that receives the key.</param>
	/// <param name="key">The key to press.</param>
	/// <param name="isControlHeld">Whether Ctrl is held down while the key is pressed.</param>
	/// <returns>Whether a handler took the key.</returns>
	public static bool PressKey(TextBox input, Key key, bool isControlHeld = false)
	{
		PresentationSource source = PresentationSource.FromVisual(input) ?? throw new InvalidOperationException("The input is not shown.");
		KeyboardDevice device = isControlHeld ? new ControlHeldKeyboardDevice() : Keyboard.PrimaryDevice;

		var e = new KeyEventArgs(keyboard: device, inputSource: source, timestamp: 0, key)
		{
			RoutedEvent = Keyboard.PreviewKeyDownEvent,
			Source = input,
		};

		input.RaiseEvent(e);
		return e.Handled;
	}

	/// <summary>Raises a press and a release of the left button over a row of the list.</summary>
	/// <param name="list">The list that holds the row.</param>
	/// <param name="rowIndex">The index of the row.</param>
	public static void ClickRow(ListBox list, int rowIndex)
	{
		var container = (ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(rowIndex);

		foreach (RoutedEvent routedEvent in new[] { UIElement.PreviewMouseLeftButtonDownEvent, UIElement.PreviewMouseLeftButtonUpEvent })
		{
			var e = new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = routedEvent, Source = container };
			list.RaiseEvent(e);
		}
	}

	/// <summary>
	/// Lays out an element and everything below it, which realizes the containers of a list and applies
	/// their templates.
	/// </summary>
	public static void UpdateLayout(UIElement element) => element.UpdateLayout();

	/// <summary>Gives the color of a solid brush.</summary>
	public static Color ColorOf(Brush? brush) => ((SolidColorBrush)brush!).Color;

	/// <summary>
	/// Gives the background that the chrome of a row container draws, which is the active color while the row
	/// is active.
	/// </summary>
	public static Color ActiveBackgroundOf(DependencyObject container)
	{
		Border chrome = TestHost.FindVisualDescendants<Border>(container).First();
		return ColorOf(chrome.Background);
	}

	/// <summary>Gives the laid-out width of an element.</summary>
	public static double WidthOf(FrameworkElement element) => element.ActualWidth;

	/// <summary>Measures and arranges an element that no window shows, then lays out everything below it.</summary>
	public static void LayOut(FrameworkElement element)
	{
		element.Measure(new Size(width: 800.0, height: 600.0));
		element.Arrange(new Rect(x: 0.0, y: 0.0, width: 800.0, height: 600.0));
		element.UpdateLayout();
	}

	/// <summary>Gives the opacity of the first text block of a row that draws the text.</summary>
	public static double OpacityOfText(DependencyObject container, string text) =>
		TestHost.FindVisualDescendants<TextBlock>(container).First(textBlock => TextOf(textBlock) == text).Opacity;

	/// <summary>Gives the opacity of the panel that holds the default row of an item.</summary>
	public static double RowOpacityOf(DependencyObject container) => TestHost.FindVisualDescendants<DockPanel>(container).First().Opacity;

	/// <summary>
	/// Counts the row containers the list realized, which is fewer than its rows when it virtualizes.
	/// </summary>
	public static int RealizedRowCount(ListBox list) => TestHost.FindVisualDescendants<ListBoxItem>(list).Count();

	/// <summary>Gives the container of a row, which exists while the row is realized.</summary>
	public static DependencyObject ContainerOf(ListBox list, int rowIndex) => list.ItemContainerGenerator.ContainerFromIndex(rowIndex);

	/// <summary>Creates a template whose rows draw a border carrying <see cref="MarkerTag"/>.</summary>
	public static DataTemplate CreateMarkerTemplate()
	{
		var border = new FrameworkElementFactory(typeof(Border));

		border.SetValue(FrameworkElement.TagProperty, MarkerTag);

		return new DataTemplate { VisualTree = border };
	}

	/// <summary>Reports whether a row container holds a row that a marker template drew.</summary>
	public static bool IsMarkerRow(DependencyObject container) =>
		TestHost.FindVisualDescendants<Border>(container).Any(border => Equals(border.Tag, MarkerTag));

	/// <summary>Gives the least height of the panel that the default row of an item draws.</summary>
	public static double RowMinHeightOf(DependencyObject container) => TestHost.FindVisualDescendants<DockPanel>(container).First().MinHeight;

	/// <summary>Gives the texts of the runs that a row draws bold, in order.</summary>
	public static IReadOnlyList<string> BoldTextsOf(DependencyObject container)
	{
		return
		[
			.. TestHost
				.FindVisualDescendants<TextBlock>(container)
				.SelectMany(textBlock => textBlock.Inlines.OfType<Run>())
				.Where(run => run.FontWeight == FontWeights.Bold)
				.Select(run => run.Text),
		];
	}

	/// <summary>Gives the texts of the text blocks that a row draws, in order.</summary>
	public static IReadOnlyList<string> TextsOf(DependencyObject container) =>
		[.. TestHost.FindVisualDescendants<TextBlock>(container).Select(TextOf)];

	/// <summary>Gives the texts of the text blocks that a row draws struck through, in order.</summary>
	public static IReadOnlyList<string> StruckThroughTextsOf(DependencyObject container) =>
		[.. TestHost.FindVisualDescendants<TextBlock>(container).Where(textBlock => textBlock.TextDecorations.Count > 0).Select(TextOf)];

	/// <summary>Gives the text that a text block draws, whether it holds a text or runs.</summary>
	private static string TextOf(TextBlock textBlock) =>
		textBlock.Inlines.Count > 0 ? string.Concat(textBlock.Inlines.OfType<Run>().Select(run => run.Text)) : textBlock.Text;

	/// <summary>
	/// Gives the images that a row shows; the default template keeps the image of a row without an icon in the tree
	/// and hides it.
	/// </summary>
	public static IReadOnlyList<ImageSource?> ImagesOf(DependencyObject container) =>
		[.. TestHost.FindVisualDescendants<Image>(container).Where(image => image.Visibility == Visibility.Visible).Select(image => image.Source)];

	/// <summary>Creates an image to return from the icon hook.</summary>
	public static ImageSource CreateImage() => new DrawingImage();

	/// <summary>Gives the name that the automation peer of an element reports to a screen reader.</summary>
	public static string AutomationNameOf(DependencyObject element) => UIElementAutomationPeer.CreatePeerForElement((UIElement)element).GetName();

	/// <summary>Reports whether an element holds the keyboard focus.</summary>
	public static bool IsFocused(UIElement element) => element.IsKeyboardFocused;

	/// <summary>
	/// Reports whether an element takes part in the layout, which the presenter decides by showing or hiding it.
	/// </summary>
	public static bool IsShown(UIElement element) => element.Visibility == Visibility.Visible;

	/// <summary>Measures where the frame of the open window sits against the host, as the screen shows it.</summary>
	/// <param name="frame">The frame that draws the window.</param>
	/// <param name="host">The element the window is placed against.</param>
	/// <returns>The gap above the frame, and the gaps left and right of it, in device-independent units.</returns>
	public static (double Top, double Left, double Right) MeasureGaps(FrameworkElement frame, FrameworkElement host)
	{
		double scale = PresentationSource.FromVisual(host)!.CompositionTarget!.TransformToDevice.M11;

		Point hostTopLeft = host.PointToScreen(new Point(0.0, 0.0));
		Point hostTopRight = host.PointToScreen(new Point(host.ActualWidth, 0.0));
		Point frameTopLeft = frame.PointToScreen(new Point(0.0, 0.0));
		Point frameTopRight = frame.PointToScreen(new Point(frame.ActualWidth, 0.0));

		return ((frameTopLeft.Y - hostTopLeft.Y) / scale, (frameTopLeft.X - hostTopLeft.X) / scale, (hostTopRight.X - frameTopRight.X) / scale);
	}
}
