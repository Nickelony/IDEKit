using Nickelony.CodeKit.Editor.FindReplace;
#if AVALONIA
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using Nickelony.CodeKit.Editor.Avalonia.FindReplace;
using ButtonBase = Avalonia.Controls.Button;
using Element = Avalonia.Controls.Control;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using Nickelony.CodeKit.Editor.Wpf.FindReplace;
using Element = System.Windows.FrameworkElement;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers the layout of the find bar in each engine: the width that the grip sets and its bounds, the square primitives, and the lists that open from
/// the keyboard (the recent texts of a box, and the menu of the split button).
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class FindBarWidgetLayoutTests
{
	// The gap between two rows of the bar, which the default template declares.
	private const double RowSpacing = 4.0;

	private static Control PartOf(FindBar bar, string name) =>
#if AVALONIA
		bar.GetVisualDescendants().OfType<Control>().Single(element => element.Name == name);
#else
		(Control)bar.Template.FindName(name, bar);
#endif

	private static void Settle()
	{
		for (int round = 0; round < 6; round++)
		{
#if AVALONIA
			TestHost.PumpDispatcher(dispatcher: null, DispatcherPriority.Background);
#else
			TestHost.PumpDispatcher(Dispatcher.CurrentDispatcher, DispatcherPriority.Background);
#endif
		}
	}

	private static double WidthOf(Element element) =>
#if AVALONIA
		element.Bounds.Width;
#else
		element.ActualWidth;
#endif

	private static double HeightOf(Element element) =>
#if AVALONIA
		element.Bounds.Height;
#else
		element.ActualHeight;
#endif

	private static Point PositionIn(Element element, Element ancestor) =>
#if AVALONIA
		element.TranslatePoint(new Point(0.0, 0.0), ancestor)!.Value;
#else
		element.TranslatePoint(new Point(0.0, 0.0), ancestor);
#endif

	private static double TopOf(Element element, Element ancestor) => PositionIn(element, ancestor).Y;

	private static double BottomOf(Element element, Element ancestor) => PositionIn(element, ancestor).Y + HeightOf(element);

	// The frame that draws the border of a box: the border around the grid that holds the box and its buttons.
	private static Border FrameOfBox(Control box)
	{
#if AVALONIA
		return box.GetVisualAncestors().OfType<Border>().First();
#else
		DependencyObject? parent = VisualTreeHelper.GetParent(box);

		while (parent is not Border and not null)
			parent = VisualTreeHelper.GetParent(parent);

		return (Border)parent!;
#endif
	}

	private static void SetEditorWidth(Grid layout, double width) => layout.Width = width;

	// A bar over an editor of a fixed width, in a window.
	private static (FindBar Bar, TextEditor Editor, Grid Layout, HostWindow Window) Show(double editorWidth = 800.0, string text = "foo foo foo\nbar")
	{
		var editor = new TextEditor { Document = new TextDocument(text), FontSize = 12.0 };
		var bar = new FindBar(editor);
		var layout = new Grid { Width = editorWidth, Height = 300.0 };

		layout.Children.Add(editor);
		layout.Children.Add(bar);

		HostWindow window = TestHost.ShowInHostWindow(layout);

		TestWindowActivation.Activate(window);

		bar.Open(showReplace: false);
		Settle();

		return (bar, editor, layout, window);
	}

	private static IEnumerable<Border> BordersOf(FindBar bar) =>
#if AVALONIA
		bar.GetVisualDescendants().OfType<Border>();
#else
		TestHost.FindVisualDescendants<Border>(bar);
#endif

	private static Border FrameOf(FindBar bar) =>
#if AVALONIA
		bar.GetVisualChildren().OfType<Border>().First();
#else
		(Border)VisualTreeHelper.GetChild(bar, 0);
#endif

	// The distance of a drag, as the thumb reports it: a drag to the left is negative.
	private static void Drag(Control grip, double horizontalChange) =>
#if AVALONIA
		grip.RaiseEvent(new VectorEventArgs { RoutedEvent = Thumb.DragDeltaEvent, Vector = new Vector(horizontalChange, 0.0) });
#else
		grip.RaiseEvent(new DragDeltaEventArgs(horizontalChange, verticalChange: 0.0) { RoutedEvent = Thumb.DragDeltaEvent });
#endif

	private static void LetGo(Control grip) =>
#if AVALONIA
		grip.RaiseEvent(new VectorEventArgs { RoutedEvent = Thumb.DragCompletedEvent, Vector = default });
#else
		grip.RaiseEvent(new DragCompletedEventArgs(horizontalChange: 0.0, verticalChange: 0.0, canceled: false) { RoutedEvent = Thumb.DragCompletedEvent });
#endif

	private static string? NameOfPart(Control part) => AutomationProperties.GetName(part);

	private static ContextMenu OpenMenuOf(FindBar bar) => bar.ActiveMenu!;

	private static void CloseMenu(ContextMenu menu) =>
#if AVALONIA
		menu.Close();
#else
		menu.IsOpen = false;
#endif

	private static void Click(Control element) => element.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

	private static string HistoryTextOf(MenuItem item) => ((TextBlock)item.Header!).Text!;

	// The name and the key of an item of the menu of the split button: a header and a gesture text on WPF, and a header of two texts on Avalonia.
	private static string LabelOf(MenuItem item) =>
#if AVALONIA
		((TextBlock)((Grid)item.Header!).Children[0]).Text!;
#else
		(string)item.Header!;
#endif

	private static string KeyOf(MenuItem item) =>
#if AVALONIA
		((TextBlock)((Grid)item.Header!).Children[1]).Text!;
#else
		item.InputGestureText;
#endif

	[TestMethod]
	public void Width_WithNoChoice_IsTheMinimumOfTheKey()
	{
		(FindBar bar, _, _, HostWindow window) = Show();

		using (window)
		{
			Assert.IsTrue(double.IsNaN(bar.RequestedWidth));
			Assert.AreEqual(460.0, bar.MinBarWidth, "The key defaults to the width of the bar before it had a grip.");
			Assert.AreEqual(bar.MinBarWidth, WidthOf(bar));
		}
	}

	[TestMethod]
	public void Width_ARequestBetweenTheBounds_IsTheWidthOfTheBar()
	{
		(FindBar bar, _, _, HostWindow window) = Show();

		using (window)
		{
			bar.RequestedWidth = 600.0;
			Settle();

			Assert.AreEqual(600.0, WidthOf(bar));
		}
	}

	[TestMethod]
	public void Width_TheMaximumIsTheWidthOfTheEditorLessTheMarginsAndAGap_AndTheMinimumIsTheLeast()
	{
		(FindBar bar, _, _, HostWindow window) = Show(editorWidth: 800.0);

		using (window)
		{
			Assert.AreEqual(800.0 - bar.Margin.Left - bar.Margin.Right - 16.0, bar.MaxBarWidth);

			bar.RequestedWidth = 5000.0;
			Settle();

			Assert.AreEqual(bar.MaxBarWidth, WidthOf(bar), "A request past the editor is held at the maximum.");

			bar.RequestedWidth = 40.0;
			Settle();

			Assert.AreEqual(bar.MinBarWidth, WidthOf(bar), "A request under the minimum is held at the minimum.");
		}
	}

	[TestMethod]
	public void Width_AnEditorThatShrinksAndGrowsAgain_TakesTheBarAlongAndGivesBackTheChosenWidth()
	{
		(FindBar bar, _, Grid layout, HostWindow window) = Show(editorWidth: 800.0);

		using (window)
		{
			bar.RequestedWidth = 700.0;
			Settle();

			SetEditorWidth(layout, 520.0);
			Settle();

			Assert.AreEqual(bar.MaxBarWidth, WidthOf(bar));
			Assert.AreEqual(700.0, bar.RequestedWidth, "The width that the user chose is kept.");

			SetEditorWidth(layout, 800.0);
			Settle();

			Assert.AreEqual(700.0, WidthOf(bar));
		}
	}

	[TestMethod]
	public void Width_AnEditorNarrowerThanTheMinimum_NeverMakesTheBarNarrowerThanIt()
	{
		(FindBar bar, _, Grid layout, HostWindow window) = Show(editorWidth: 800.0);

		using (window)
		{
			SetEditorWidth(layout, 300.0);
			Settle();

			Assert.AreEqual(bar.MinBarWidth, bar.MaxBarWidth);
		}
	}

	[TestMethod]
	public void Width_ANegativeRequest_IsRejected()
	{
		(FindBar bar, _, _, HostWindow window) = Show();

		using (window)
			Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => bar.RequestedWidth = -1.0);
	}

	[TestMethod]
	public void Grip_ADragToTheLeft_WidensTheBar_AndLettingGoRaisesResizeCompleted()
	{
		(FindBar bar, _, _, HostWindow window) = Show();

		using (window)
		{
			Control grip = PartOf(bar, FindBar.ResizeGripPartName);
			int completed = 0;

			bar.ResizeCompleted += (_, _) => completed++;

			Drag(grip, -80.0);
			Settle();

			Assert.AreEqual(bar.MinBarWidth + 80.0, WidthOf(bar));
			Assert.AreEqual(bar.MinBarWidth + 80.0, bar.RequestedWidth);

			Drag(grip, 30.0);
			LetGo(grip);
			Settle();

			Assert.AreEqual(bar.MinBarWidth + 50.0, WidthOf(bar), "A drag to the right narrows the bar.");
			Assert.AreEqual(1, completed);
		}
	}

	[TestMethod]
	public void Grip_ADragPastTheMinimum_LeavesTheBarAtTheMinimum_AndThrowsNothing()
	{
		(FindBar bar, _, _, HostWindow window) = Show();

		using (window)
		{
			Control grip = PartOf(bar, FindBar.ResizeGripPartName);

			Drag(grip, 100.0);
			Settle();

			Assert.AreEqual(bar.MinBarWidth, WidthOf(bar), "A drag to the right of the minimum is held at the minimum.");
			Assert.AreEqual(bar.MinBarWidth, bar.RequestedWidth);

			Drag(grip, bar.MinBarWidth + 1000.0);
			Settle();

			Assert.AreEqual(bar.MinBarWidth, WidthOf(bar), "A drag past zero is held at the minimum too.");
			Assert.AreEqual(bar.MinBarWidth, bar.RequestedWidth);

			bar.RequestedWidth = bar.MinBarWidth + 120.0;
			Settle();
			Drag(grip, 5000.0);
			Settle();

			Assert.AreEqual(bar.MinBarWidth, WidthOf(bar), "A wide bar that is dragged past zero ends at the minimum.");
		}
	}

	[TestMethod]
	public void Grip_ADragPastTheWidthOfTheEditor_StopsAtTheMaximum()
	{
		(FindBar bar, _, _, HostWindow window) = Show(editorWidth: 800.0);

		using (window)
		{
			Control grip = PartOf(bar, FindBar.ResizeGripPartName);

			Drag(grip, -5000.0);
			Settle();

			Assert.AreEqual(bar.MaxBarWidth, WidthOf(bar));
			Assert.AreEqual(bar.MaxBarWidth, bar.RequestedWidth, "The request is the width where the drag stopped.");
		}
	}

	[TestMethod]
	public void Grip_SitsAtTheBottomLeftOfTheBar_AndHasAName()
	{
		(FindBar bar, _, _, HostWindow window) = Show();

		using (window)
		{
			Control grip = PartOf(bar, FindBar.ResizeGripPartName);
			Control chevron = PartOf(bar, FindBar.ReplaceTogglePartName);
			Control scope = PartOf(bar, FindBar.ScopePartName);

			Point gripAt = PositionIn(grip, bar);
			Point scopeAt = PositionIn(scope, bar);

			Assert.IsLessThan(scopeAt.X, gripAt.X, "The grip is left of the list of scopes.");
			Assert.IsGreaterThanOrEqualTo(scopeAt.Y - 8.0, gripAt.Y, "The grip is in the last row.");
			Assert.IsNotNull(grip.Cursor);
			Assert.AreEqual("Resize the find widget", NameOfPart(grip));
			Assert.IsLessThan(gripAt.X + 1.0, PositionIn(chevron, bar).X, "The grip sits under the chevron.");
		}
	}

	[TestMethod]
	public void Rows_WithTheReplaceRowHiddenAndShown_AreOneSpacingApart()
	{
		(FindBar bar, _, _, HostWindow window) = Show();

		using (window)
		{
			Border findFrame = FrameOfBox(PartOf(bar, FindBar.FindInputPartName));
			Control scope = PartOf(bar, FindBar.ScopePartName);
			Control chevron = PartOf(bar, FindBar.ReplaceTogglePartName);

			Assert.AreEqual(RowSpacing, TopOf(scope, bar) - BottomOf(findFrame, bar), "A hidden replace row takes no room.");
			Assert.AreEqual(BottomOf(findFrame, bar), BottomOf(chevron, bar), "The chevron is as high as the one row.");

			bar.Open(showReplace: true);
			Settle();

			Border replaceFrame = FrameOfBox(PartOf(bar, FindBar.ReplaceInputPartName));

			Assert.AreEqual(RowSpacing, TopOf(replaceFrame, bar) - BottomOf(findFrame, bar));
			Assert.AreEqual(RowSpacing, TopOf(scope, bar) - BottomOf(replaceFrame, bar));
			Assert.AreEqual(BottomOf(replaceFrame, bar), BottomOf(chevron, bar), "The chevron is as high as the two rows.");

			((ToggleButton)chevron).IsChecked = false;
			Settle();

			Assert.IsFalse(bar.IsReplaceVisible);
			Assert.AreEqual(RowSpacing, TopOf(scope, bar) - BottomOf(findFrame, bar), "The row takes no room again once it is hidden.");
		}
	}

	[TestMethod]
	public void Primitives_HaveNoCornerRadius_AndOnlyTheFrameOfTheBarHasOne()
	{
		(FindBar bar, _, _, HostWindow window) = Show();

		using (window)
		{
			bar.Open(showReplace: true);
			bar.Query = new FindQuery("foo");
			Settle();

			var rounded = BordersOf(bar).Where(static border => border.CornerRadius != default).ToList();

			Assert.HasCount(1, rounded, "Only the frame of the bar is rounded.");
			Assert.AreEqual(bar.CornerRadius, rounded[0].CornerRadius);
			Assert.IsTrue(ReferenceEquals(FrameOf(bar), rounded[0]), "The frame is the root of the template.");
		}
	}

#if !AVALONIA
	[TestMethod]
	public void StyleKeys_AHostThatMapsThem_StylesTheButtonsTheSwitchesTheBoxesAndTheList()
	{
		var editor = new TextEditor { Document = new TextDocument("foo") };
		var bar = new FindBar(editor);

		Style Mapped(Type target) => new(target) { Setters = { new Setter(FrameworkElement.TagProperty, "mapped") } };

		bar.Resources[EditorResourceKeys.FindBarButtonStyle] = Mapped(typeof(Button));
		bar.Resources[EditorResourceKeys.FindBarToggleButtonStyle] = Mapped(typeof(ToggleButton));
		bar.Resources[EditorResourceKeys.FindBarInputStyle] = Mapped(typeof(TextBox));
		bar.Resources[EditorResourceKeys.FindBarComboBoxStyle] = Mapped(typeof(ComboBox));
		bar.Resources[EditorResourceKeys.FindBarSplitButtonStyle] = Mapped(typeof(Button));

		var layout = new Grid();

		layout.Children.Add(editor);
		layout.Children.Add(bar);

		using HostWindow window = TestHost.ShowInHostWindow(layout);

		bar.Open(showReplace: true);
		Settle();

		string[] parts =
		[
			FindBar.NextPartName,
			FindBar.NextMenuPartName,
			FindBar.ClosePartName,
			FindBar.ReplacePartName,
			FindBar.ReplaceAllPartName,
			FindBar.ClearFindPartName,
			FindBar.FindHistoryPartName,
			FindBar.ReplaceHistoryPartName,
			FindBar.MatchCasePartName,
			FindBar.MatchWholeWordPartName,
			FindBar.UseRegexPartName,
			FindBar.PreserveCasePartName,
			FindBar.ReplaceTogglePartName,
			FindBar.FindInputPartName,
			FindBar.ReplaceInputPartName,
			FindBar.ScopePartName,
		];

		foreach (string part in parts)
			Assert.AreEqual("mapped", PartOf(bar, part).Tag, part);
	}
#endif

	// The nearest thing to a glyph that a button holds: the icon of the button, which is the content of the part.
	private static Element IconOfButton(Control button) => (Element)((ContentControl)button).Content!;

	private static double CenterXOf(Element element, Element ancestor) => PositionIn(element, ancestor).X + (WidthOf(element) / 2.0);

	private static double CenterYOf(Element element, Element ancestor) => TopOf(element, ancestor) + (HeightOf(element) / 2.0);

	private static double RightOf(Element element, Element ancestor) => PositionIn(element, ancestor).X + WidthOf(element);

	private static void Focus(Control box)
	{
		_ = box.Focus();
		Settle();
	}

	// The chevron is as high as the rows of the boxes: it starts where the query frame starts and ends where the last frame ends.
	private static void AssertChevronMatchesTheBoxes(FindBar bar, string state)
	{
		Control chevron = PartOf(bar, FindBar.ReplaceTogglePartName);
		Border findFrame = FrameOfBox(PartOf(bar, FindBar.FindInputPartName));
		Element lastFrame = bar.IsReplaceVisible ? FrameOfBox(PartOf(bar, FindBar.ReplaceInputPartName)) : findFrame;

		Assert.AreEqual(TopOf(findFrame, bar), TopOf(chevron, bar), 0.01, $"The chevron starts with the query frame ({state}).");
		Assert.AreEqual(BottomOf(lastFrame, bar), BottomOf(chevron, bar), 0.01, $"The chevron ends with the last frame ({state}).");
	}

	// The in-box button sits inside its frame, centered in it, with its glyph centered in it; the result is the gap between the right edges.
	private static double AssertInBoxButtonSitsInItsFrame(FindBar bar, string buttonName, Border frame)
	{
		Control button = PartOf(bar, buttonName);
		Element icon = IconOfButton(button);
		double inset = RightOf(frame, bar) - RightOf(button, bar);

		Assert.IsGreaterThanOrEqualTo(1.0 - 0.01, inset, $"{buttonName} ends inside the border of its frame.");
		Assert.IsGreaterThanOrEqualTo(TopOf(frame, bar) + 1.0 - 0.01, TopOf(button, bar), $"{buttonName} starts below the top border.");
		Assert.IsLessThanOrEqualTo(BottomOf(frame, bar) - 1.0 + 0.01, BottomOf(button, bar), $"{buttonName} ends above the bottom border.");
		Assert.AreEqual(CenterYOf(frame, bar), CenterYOf(button, bar), 0.5, $"{buttonName} is centered in its frame.");

		Assert.AreEqual(CenterXOf(button, bar), CenterXOf(icon, bar), 0.5, $"The glyph of {buttonName} is centered across the button.");
		Assert.AreEqual(CenterYOf(button, bar), CenterYOf(icon, bar), 0.5, $"The glyph of {buttonName} is centered along the button.");

		// The glyph is whole when it lies in the content area of the button, which is the face less its ring and its padding.
		var buttonControl = (ContentControl)button;
		double slotLeft = PositionIn(button, bar).X + buttonControl.BorderThickness.Left + buttonControl.Padding.Left;
		double slotRight = RightOf(button, bar) - buttonControl.BorderThickness.Right - buttonControl.Padding.Right;

		Assert.IsGreaterThanOrEqualTo(slotLeft - 0.01, PositionIn(icon, bar).X, $"The glyph of {buttonName} is not cut on the left.");
		Assert.IsLessThanOrEqualTo(slotRight + 0.01, RightOf(icon, bar), $"The glyph of {buttonName} is not cut on the right.");

		return inset;
	}

	private static void AssertFocusChangesNothingAboutTheBoxes(FindBar bar)
	{
		bar.Open(showReplace: true);
		Settle();

		Control findBox = PartOf(bar, FindBar.FindInputPartName);
		Control replaceBox = PartOf(bar, FindBar.ReplaceInputPartName);
		Border findFrame = FrameOfBox(findBox);
		Border replaceFrame = FrameOfBox(replaceBox);

		bar.Query = new FindQuery("foo");
		Settle();

		double findWidth = WidthOf(findFrame);
		double findHeight = HeightOf(findFrame);
		double replaceWidth = WidthOf(replaceFrame);
		double replaceHeight = HeightOf(replaceFrame);

		AssertChevronMatchesTheBoxes(bar, "at rest");

		foreach ((string state, Control box) in new[] { ("the query box has the focus", findBox), ("the replace box has the focus", replaceBox) })
		{
			Focus(box);

			Assert.AreEqual(findWidth, WidthOf(findFrame), 0.01, $"The query frame keeps its width while {state}.");
			Assert.AreEqual(findHeight, HeightOf(findFrame), 0.01, $"The query frame keeps its height while {state}.");
			Assert.AreEqual(replaceWidth, WidthOf(replaceFrame), 0.01, $"The replace frame keeps its width while {state}.");
			Assert.AreEqual(replaceHeight, HeightOf(replaceFrame), 0.01, $"The replace frame keeps its height while {state}.");

			AssertChevronMatchesTheBoxes(bar, state);
		}

		double clearInset = AssertInBoxButtonSitsInItsFrame(bar, FindBar.FindHistoryPartName, findFrame);
		double replaceInset = AssertInBoxButtonSitsInItsFrame(bar, FindBar.ReplaceHistoryPartName, replaceFrame);

		_ = AssertInBoxButtonSitsInItsFrame(bar, FindBar.ClearFindPartName, findFrame);

		Assert.AreEqual(clearInset, replaceInset, 0.01, "The buttons of both boxes end the same distance inside their frames.");
	}

	[TestMethod]
	public void Chevron_AndTheBoxes_ShareTheirRows_WithAndWithoutFocus()
	{
		(FindBar bar, _, _, HostWindow window) = Show();

		using (window)
		{
			Focus(PartOf(bar, FindBar.FindInputPartName));
			AssertChevronMatchesTheBoxes(bar, "the replace row is hidden");

			AssertFocusChangesNothingAboutTheBoxes(bar);
		}
	}

	[TestMethod]
	public void InBoxButtons_SitInsideTheFrameOfBothBoxes_WithOneInsetAndCentered()
	{
		(FindBar bar, _, _, HostWindow window) = Show();

		using (window)
		{
			bar.Open(showReplace: true);
			bar.Query = new FindQuery("foo");
			Settle();

			Border findFrame = FrameOfBox(PartOf(bar, FindBar.FindInputPartName));
			Border replaceFrame = FrameOfBox(PartOf(bar, FindBar.ReplaceInputPartName));

			double findInset = AssertInBoxButtonSitsInItsFrame(bar, FindBar.FindHistoryPartName, findFrame);
			double replaceInset = AssertInBoxButtonSitsInItsFrame(bar, FindBar.ReplaceHistoryPartName, replaceFrame);

			_ = AssertInBoxButtonSitsInItsFrame(bar, FindBar.ClearFindPartName, findFrame);

			Assert.AreEqual(findInset, replaceInset, 0.01);
		}
	}

	[TestMethod]
	public void Boxes_WithTheReplaceRowShown_EndAtTheSameEdge()
	{
		(FindBar bar, _, _, HostWindow window) = Show();

		using (window)
		{
			bar.Open(showReplace: true);
			Settle();

			AssertTheBoxesEndAtTheSameEdge(bar);

			// A narrower row of buttons or a wider bar moves both edges together.
			bar.RequestedWidth = 640.0;
			Settle();

			AssertTheBoxesEndAtTheSameEdge(bar);
		}
	}

	private static void AssertTheBoxesEndAtTheSameEdge(FindBar bar)
	{
		Border findFrame = FrameOfBox(PartOf(bar, FindBar.FindInputPartName));
		Border replaceFrame = FrameOfBox(PartOf(bar, FindBar.ReplaceInputPartName));

		Assert.AreEqual(RightOf(findFrame, bar), RightOf(replaceFrame, bar), 0.5, "The two boxes end at one edge.");
		Assert.AreEqual(RightOf(PartOf(bar, FindBar.ClosePartName), bar), RightOf(PartOf(bar, FindBar.ReplaceAllPartName), bar), 0.5, "Replace All sits under Close.");
	}

#if !AVALONIA
	// The metrics that a host brings with the styles of its own library: a taller button with a minimum width and a padding, a box that draws its own chrome
	// and has a padding, and a taller list.
	private static Style HostStyle(string target) =>
		(Style)XamlReader.Parse(
			$$"""
			<Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" TargetType="{{target}}">
				<Setter Property="Height" Value="24" />
				<Setter Property="MinHeight" Value="24" />
				<Setter Property="MinWidth" Value="24" />
				<Setter Property="Margin" Value="2" />
				<Setter Property="Padding" Value="3" />
				<Setter Property="BorderThickness" Value="1" />
				<Setter Property="Template">
					<Setter.Value>
						<ControlTemplate TargetType="{{target}}">
							<Border Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}" Padding="{TemplateBinding Padding}" ClipToBounds="True">
								<ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center" />
							</Border>
						</ControlTemplate>
					</Setter.Value>
				</Setter>
			</Style>
			"""
		);

	private static Style HostInputStyle() =>
		(Style)XamlReader.Parse(
			"""
			<Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="TextBox">
				<Setter Property="Height" Value="28" />
				<Setter Property="MinHeight" Value="28" />
				<Setter Property="Margin" Value="2" />
				<Setter Property="Padding" Value="3" />
				<Setter Property="BorderThickness" Value="1" />
				<Setter Property="FocusVisualStyle" Value="{DynamicResource {x:Static SystemParameters.FocusVisualStyleKey}}" />
				<Setter Property="Template">
					<Setter.Value>
						<ControlTemplate TargetType="TextBox">
							<Border Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}" Padding="{TemplateBinding Padding}">
								<ScrollViewer x:Name="PART_ContentHost" />
							</Border>
						</ControlTemplate>
					</Setter.Value>
				</Setter>
			</Style>
			"""
		);

	private static FindBar ShowWithHostStyles(out HostWindow window)
	{
		var editor = new TextEditor { Document = new TextDocument("foo foo foo\nbar"), FontSize = 12.0 };
		var bar = new FindBar(editor);
		var layout = new Grid { Width = 800.0, Height = 300.0 };

		bar.Resources[EditorResourceKeys.FindBarButtonStyle] = HostStyle("Button");
		bar.Resources[EditorResourceKeys.FindBarSplitButtonStyle] = HostStyle("Button");
		bar.Resources[EditorResourceKeys.FindBarToggleButtonStyle] = HostStyle("ToggleButton");
		bar.Resources[EditorResourceKeys.FindBarInputStyle] = HostInputStyle();

		var comboStyle = new Style(typeof(ComboBox), (Style)bar.FindResource(EditorResourceKeys.FindBarComboBoxStyle));

		comboStyle.Setters.Add(new Setter(FrameworkElement.HeightProperty, 28.0));
		comboStyle.Setters.Add(new Setter(FrameworkElement.MinHeightProperty, 28.0));

		bar.Resources[EditorResourceKeys.FindBarComboBoxStyle] = comboStyle;

		layout.Children.Add(editor);
		layout.Children.Add(bar);

		window = TestHost.ShowInHostWindow(layout);

		TestWindowActivation.Activate(window);

		bar.Open(showReplace: false);
		Settle();

		return bar;
	}

	[TestMethod]
	public void Chevron_AndTheBoxes_ShareTheirRows_AHostThatMapsTheStyles_WithAndWithoutFocus()
	{
		FindBar bar = ShowWithHostStyles(out HostWindow window);

		using (window)
		{
			Focus(PartOf(bar, FindBar.FindInputPartName));
			AssertChevronMatchesTheBoxes(bar, "the replace row is hidden");

			AssertFocusChangesNothingAboutTheBoxes(bar);
		}
	}

	[TestMethod]
	public void InBoxButtons_AHostThatMapsTheStyles_SitInsideTheFrameOfBothBoxes_WithOneInsetAndCentered()
	{
		FindBar bar = ShowWithHostStyles(out HostWindow window);

		using (window)
		{
			bar.Open(showReplace: true);
			bar.Query = new FindQuery("foo");
			Settle();

			Border findFrame = FrameOfBox(PartOf(bar, FindBar.FindInputPartName));
			Border replaceFrame = FrameOfBox(PartOf(bar, FindBar.ReplaceInputPartName));

			double findInset = AssertInBoxButtonSitsInItsFrame(bar, FindBar.FindHistoryPartName, findFrame);
			double replaceInset = AssertInBoxButtonSitsInItsFrame(bar, FindBar.ReplaceHistoryPartName, replaceFrame);

			_ = AssertInBoxButtonSitsInItsFrame(bar, FindBar.ClearFindPartName, findFrame);

			Assert.AreEqual(findInset, replaceInset, 0.01);
		}
	}

	[TestMethod]
	public void Boxes_AHostThatMapsTheStyles_DrawNoFocusVisualOfTheirOwn_AndEndAtTheSameEdge_AtTwoScales()
	{
		FindBar bar = ShowWithHostStyles(out HostWindow window);

		using (window)
		{
			bar.Open(showReplace: true);
			Settle();

			foreach (string name in new[] { FindBar.FindInputPartName, FindBar.ReplaceInputPartName })
				Assert.IsNull(PartOf(bar, name).FocusVisualStyle, $"{name} leaves the focus cue to its frame.");

			foreach (double scale in new[] { 1.0, 1.5 })
			{
				VisualTreeHelper.SetRootDpi(window, new DpiScale(scale, scale));
				window.UpdateLayout();
				Settle();

				AssertTheBoxesEndAtTheSameEdge(bar);
			}
		}
	}

	[TestMethod]
	public void SplitHalves_AHostThatMapsTheStyles_HaveNoRingOfTheirOwn()
	{
		FindBar bar = ShowWithHostStyles(out HostWindow window);

		using (window)
		{
			foreach (string name in new[] { FindBar.NextPartName, FindBar.NextMenuPartName })
			{
				Control half = PartOf(bar, name);
				Border chrome = TestHost.FindVisualDescendants<Border>(half).First();

				Assert.AreEqual(0.0, chrome.BorderThickness.Left + chrome.BorderThickness.Top + chrome.BorderThickness.Right + chrome.BorderThickness.Bottom, name);
				Assert.AreEqual(half.ActualWidth, chrome.ActualWidth, 0.01, name);
				Assert.AreEqual(half.ActualHeight, chrome.ActualHeight, 0.01, name);
			}
		}
	}

	[TestMethod]
	public void Rows_AHostThatMapsTheStyles_AreOneSpacingApart_AndEveryRowIsAsHighAsItsFrame()
	{
		FindBar bar = ShowWithHostStyles(out HostWindow window);

		using (window)
		{
			Border findFrame = FrameOfBox(PartOf(bar, FindBar.FindInputPartName));
			Control scope = PartOf(bar, FindBar.ScopePartName);

			Assert.AreEqual(RowSpacing, TopOf(scope, bar) - BottomOf(findFrame, bar));
			Assert.AreEqual(24.0, HeightOf(findFrame));
			Assert.AreEqual(24.0, HeightOf(scope), "The list keeps the height of the row.");

			bar.Open(showReplace: true);
			Settle();

			Border replaceFrame = FrameOfBox(PartOf(bar, FindBar.ReplaceInputPartName));

			Assert.AreEqual(RowSpacing, TopOf(replaceFrame, bar) - BottomOf(findFrame, bar));
			Assert.AreEqual(RowSpacing, TopOf(scope, bar) - BottomOf(replaceFrame, bar));

			foreach (string name in new[] { FindBar.NextPartName, FindBar.ClosePartName, FindBar.ReplacePartName, FindBar.MatchCasePartName })
				Assert.AreEqual(22.0, HeightOf(PartOf(bar, name)), name);
		}
	}
#endif

	[TestMethod]
	public void Primitives_WithoutAHost_HaveTheDefaultSizesOfTheTheme()
	{
		(FindBar bar, _, _, HostWindow window) = Show();

		using (window)
		{
			foreach (string part in new[] { FindBar.NextPartName, FindBar.ClosePartName, FindBar.MatchCasePartName })
				Assert.AreEqual(22.0, HeightOf(PartOf(bar, part)), part);

			Assert.AreEqual(24.0, HeightOf(PartOf(bar, FindBar.ScopePartName)));
		}
	}

	[TestMethod]
	public void DropDownKeys_AreAltDownAndF4_AndNothingWithAnotherModifier()
	{
		Assert.IsTrue(FindBar.IsDropDownKey(Key.Down, control: false, shift: false, alt: true));
		Assert.IsTrue(FindBar.IsDropDownKey(Key.F4, control: false, shift: false, alt: false));

		Assert.IsFalse(FindBar.IsDropDownKey(Key.Down, control: false, shift: false, alt: false));
		Assert.IsFalse(FindBar.IsDropDownKey(Key.F4, control: false, shift: false, alt: true));
		Assert.IsFalse(FindBar.IsDropDownKey(Key.Down, control: true, shift: false, alt: true));
		Assert.IsFalse(FindBar.IsDropDownKey(Key.F4, control: false, shift: true, alt: false));
	}

	[TestMethod]
	public void Escape_WhileTheListOfScopesIsOpen_LeavesTheBarOpen_AndTheNextEscapeClosesIt()
	{
		(FindBar bar, _, _, HostWindow window) = Show();

		using (window)
		{
			var scope = (ComboBox)PartOf(bar, FindBar.ScopePartName);

			scope.Focus();
			scope.IsDropDownOpen = true;
			Settle();

			_ = TestKeyEvents.RaiseKeyDown(scope, Key.Escape);

			Assert.IsTrue(bar.IsOpen, "The bar stays open under an open list.");

			scope.IsDropDownOpen = false;
			Settle();

			Assert.IsTrue(TestKeyEvents.RaiseKeyDown(scope, Key.Escape));
			Assert.IsFalse(bar.IsOpen);
		}
	}

	[TestMethod]
	public void F4_InTheFindBox_OpensTheRecentQueries_AndAChoiceGoesIntoTheBox()
	{
		(FindBar bar, _, _, HostWindow window) = Show();

		using (window)
		{
			bar.FindHistory.Add("older");
			bar.FindHistory.Add("newer");
			Settle();

			var box = (TextBox)PartOf(bar, FindBar.FindInputPartName);

			box.Focus();
			Settle();

			Assert.IsTrue(TestKeyEvents.RaiseKeyDown(box, Key.F4));

			ContextMenu menu = OpenMenuOf(bar);

			Assert.IsTrue(menu.IsOpen);
			Assert.AreSequenceEqual(["newer", "older"], menu.Items.OfType<MenuItem>().Select(HistoryTextOf));

			menu.Items.OfType<MenuItem>().Last().RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
			CloseMenu(menu);

			Assert.AreEqual("older", box.Text);
		}
	}

	[TestMethod]
	public void Escape_InAnOpenMenuOfTheBar_LeavesTheBarOpen()
	{
		(FindBar bar, _, _, HostWindow window) = Show();

		using (window)
		{
			bar.FindHistory.Add("older");
			Settle();

			var box = (TextBox)PartOf(bar, FindBar.FindInputPartName);

			box.Focus();
			Settle();

			Assert.IsTrue(TestKeyEvents.RaiseKeyDown(box, Key.F4));

			ContextMenu menu = OpenMenuOf(bar);

			Settle();

			_ = TestKeyEvents.RaiseKeyDown(menu.Items.OfType<MenuItem>().First(), Key.Escape);
			Settle();

			Assert.IsTrue(bar.IsOpen, "Escape belongs to the open menu first.");
#if AVALONIA
			// A WPF menu closes on the Escape of the input manager, which a raised event does not reach.
			Assert.IsFalse(menu.IsOpen);
#endif // AVALONIA

			CloseMenu(menu);
		}
	}

	[TestMethod]
	public void F4_InTheReplaceBoxWithNoHistory_OpensNothing()
	{
		(FindBar bar, _, _, HostWindow window) = Show();

		using (window)
		{
			bar.Open(showReplace: true);
			Settle();

			var box = (TextBox)PartOf(bar, FindBar.ReplaceInputPartName);

			box.Focus();

			Assert.IsTrue(TestKeyEvents.RaiseKeyDown(box, Key.F4), "The key is the bar's even when the list is empty.");
			Assert.IsNull(bar.ActiveMenu);
		}
	}

	[TestMethod]
	public void HistoryButton_OpensTheRecentReplacements()
	{
		(FindBar bar, _, _, HostWindow window) = Show();

		using (window)
		{
			bar.Open(showReplace: true);
			bar.ReplaceHistory.Add("first");
			Settle();

			Click(PartOf(bar, FindBar.ReplaceHistoryPartName));

			ContextMenu menu = OpenMenuOf(bar);

			Assert.IsTrue(menu.IsOpen);
			Assert.AreSequenceEqual(["first"], menu.Items.OfType<MenuItem>().Select(HistoryTextOf));

			CloseMenu(menu);
		}
	}

	[TestMethod]
	public void F4_OnTheFindNextButton_OpensTheMenuOfTheSplitButtonWithTheKeys()
	{
		(FindBar bar, _, _, HostWindow window) = Show();

		using (window)
		{
			bar.Query = new FindQuery("foo");
			Settle();

			var next = (ButtonBase)PartOf(bar, FindBar.NextPartName);

			next.Focus();
			Settle();

			Assert.IsTrue(TestKeyEvents.RaiseKeyDown(next, Key.F4));

			ContextMenu menu = OpenMenuOf(bar);
			MenuItem[] items = [.. menu.Items.OfType<MenuItem>()];

			Assert.AreSequenceEqual(["Find Next", "Find Previous", "Find All"], items.Select(LabelOf));
			Assert.AreSequenceEqual(["F3", "Shift+F3", string.Empty], items.Select(KeyOf));
			Assert.IsTrue(items[0].IsEnabled);
			Assert.IsTrue(items[1].IsEnabled);
			Assert.IsFalse(items[2].IsEnabled, "Without a host there is nowhere to list the matches.");

			CloseMenu(menu);
		}
	}

	[TestMethod]
	public void SplitButtonMenu_WithNoQuery_OffersNoStep()
	{
		(FindBar bar, _, _, HostWindow window) = Show();

		using (window)
		{
			Click(PartOf(bar, FindBar.NextMenuPartName));

			ContextMenu menu = OpenMenuOf(bar);
			MenuItem[] items = [.. menu.Items.OfType<MenuItem>()];

			Assert.IsFalse(items[0].IsEnabled);
			Assert.IsFalse(items[1].IsEnabled);
			Assert.IsFalse(items[2].IsEnabled);

			CloseMenu(menu);
		}
	}

	[TestMethod]
	public void SplitButtonMenu_FindAllIsEnabledWithAHostAndAQuery_AndItsItemsAct()
	{
		(FindBar bar, TextEditor editor, _, HostWindow window) = Show();

		using (window)
		{
			var listed = new List<FindScopeKind>();

			bar.Host = new ListingHost(listed);
			bar.Query = new FindQuery("foo");
			Settle();

			Click(PartOf(bar, FindBar.NextMenuPartName));

			MenuItem[] items = [.. OpenMenuOf(bar).Items.OfType<MenuItem>()];

			Assert.IsTrue(items[2].IsEnabled);

			items[2].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

			Assert.AreSequenceEqual([FindScopeKind.CurrentDocument], listed);

			items[0].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

			Assert.AreEqual(4, editor.SelectionStart, "Find Next moved on from the first match.");

			CloseMenu(OpenMenuOf(bar));
		}
	}

	[TestMethod]
	public void AnOpenBar_LosesItsReplaceRowAtOnce_WhenTheEditorBecomesReadOnly()
	{
		(FindBar bar, TextEditor editor, _, HostWindow window) = Show();

		using (window)
		{
			bar.Open(showReplace: true);
			bar.Query = new FindQuery("foo");
			Settle();

			Assert.IsTrue(bar.IsReplaceVisible);
			Assert.IsTrue(PartOf(bar, FindBar.ReplacePartName).IsEnabled);

			editor.IsReadOnly = true;
#if AVALONIA
			Settle();

			Assert.IsFalse(bar.IsReplaceVisible, "Avalonia reports the change of the property, so the row goes at once.");
#else
			// WPF has no change event to listen to without a handler that keeps the bar alive, so the next refresh of the states takes the row away.
			bar.Query = new FindQuery("fo");
			Settle();
#endif

			Assert.IsFalse(bar.IsReplaceVisible);
			Assert.IsFalse(PartOf(bar, FindBar.ReplacePartName).IsEnabled);
			Assert.IsFalse(PartOf(bar, FindBar.ReplaceAllPartName).IsEnabled);

			editor.IsReadOnly = false;
			Settle();

			Assert.IsFalse(bar.IsReplaceVisible, "Clearing the state leaves the row to the user.");
		}
	}

	[TestMethod]
	public void TheReplaceButtons_DoNothing_OverAReadOnlyEditor()
	{
		(FindBar bar, TextEditor editor, _, HostWindow window) = Show();

		using (window)
		{
			bar.Open(showReplace: true);
			bar.Query = new FindQuery("foo");
			bar.ReplaceText = "x";
			Settle();

			editor.IsReadOnly = true;
			Settle();

			// A click that still arrives, as through automation of a disabled button, is refused by the bar itself.
			Click(PartOf(bar, FindBar.ReplacePartName));
			Click(PartOf(bar, FindBar.ReplaceAllPartName));
			Settle();

			Assert.AreEqual("foo foo foo\nbar", editor.Text);
		}
	}

#if AVALONIA
	[TestMethod]
	public void TheReplaceAllKey_DoesNothing_OverAReadOnlyEditor()
	{
		(FindBar bar, TextEditor editor, _, HostWindow window) = Show();

		using (window)
		{
			bar.Open(showReplace: true);
			bar.Query = new FindQuery("foo");
			bar.ReplaceText = "x";
			Settle();

			editor.IsReadOnly = true;
			Settle();

			Assert.IsTrue(TestKeyEvents.RaiseKeyDown(PartOf(bar, FindBar.FindInputPartName), Key.Enter, KeyModifiers.Control | KeyModifiers.Alt));
			Settle();

			Assert.AreEqual("foo foo foo\nbar", editor.Text, "The key is taken and writes nothing.");
		}
	}
#endif

	[TestMethod]
	public void AHostThatRaisesItsOwnCancellation_EndsNothingButTheCallOfAClickOnNext()
	{
		(FindBar bar, TextEditor editor, _, HostWindow window) = Show();

		using (window)
		{
			bar.Host = new CancelingHost();
			bar.Scope = FindScopeKind.OpenDocuments;
			bar.Query = new FindQuery("foo");
			editor.Select(8, 3);
			Settle();

			// The click path runs the step as an async void, so a cancellation that the host raises must not reach the dispatcher and end the application.
			Click(PartOf(bar, FindBar.NextPartName));
			Settle();

			Assert.IsTrue(bar.IsOpen);
		}
	}

	private sealed class CancelingHost : IFindHost
	{
		public bool Supports(FindScopeKind kind) => kind == FindScopeKind.OpenDocuments;

		public FindBlock? GetBlock(int offset) => null;

		public Task<bool> TryContinueInOtherDocumentAsync(FindScopeKind kind, FindBarState state, bool forward, CancellationToken cancellationToken) =>
			Task.FromException<bool>(new OperationCanceledException("The host gave up."));

		public Task FindAllAsync(FindScopeKind kind, FindBarState state, Nickelony.CodeKit.Text.TextRange? range, CancellationToken cancellationToken) =>
			Task.CompletedTask;

		public Task<int> ReplaceAllAsync(FindScopeKind kind, FindBarState state, CancellationToken cancellationToken) => Task.FromResult(0);
	}

	private sealed class ListingHost(List<FindScopeKind> listed) : IFindHost
	{
		public bool Supports(FindScopeKind kind) => false;

		public FindBlock? GetBlock(int offset) => null;

		public Task<bool> TryContinueInOtherDocumentAsync(FindScopeKind kind, FindBarState state, bool forward, CancellationToken cancellationToken) =>
			Task.FromResult(false);

		public Task FindAllAsync(FindScopeKind kind, FindBarState state, Nickelony.CodeKit.Text.TextRange? range, CancellationToken cancellationToken)
		{
			listed.Add(kind);

			return Task.CompletedTask;
		}

		public Task<int> ReplaceAllAsync(FindScopeKind kind, FindBarState state, CancellationToken cancellationToken) => Task.FromResult(0);
	}
}
