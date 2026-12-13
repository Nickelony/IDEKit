using System.Reflection;
using Nickelony.CodeKit.Editor.FindReplace;
#if AVALONIA
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia.FindReplace;
using ButtonBase = Avalonia.Controls.Button;
using Element = Avalonia.Controls.Control;
using Path = Avalonia.Controls.Shapes.Path;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf.FindReplace;
using Element = System.Windows.FrameworkElement;
using Path = System.Windows.Shapes.Path;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers the split button of the find bar in each engine: one frame and one divider around its two halves, the main part that repeats the
/// direction of the last step in its icon, its name and its tooltip, and the icons of the items of its menu.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class FindBarSplitButtonTests
{
	private static (FindBar Bar, TextEditor Editor, HostWindow Window) Show()
	{
		TextEditor editor = TestHost.CreateEditor("foo foo foo\nbar");
		var bar = new FindBar(editor);
		HostWindow window = TestHost.ShowInHostWindow(bar);

		TestWindowActivation.Activate(window);

		bar.Open(showReplace: false);
		bar.Query = new FindQuery("foo");
		Settle();

		return (bar, editor, window);
	}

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

	private static Control PartOf(FindBar bar, string name) =>
#if AVALONIA
		bar.GetVisualDescendants().OfType<Control>().Single(element => element.Name == name);
#else
		TestHost.FindVisualDescendants<Control>(bar).Single(element => element.Name == name);
#endif

	private static IEnumerable<T> DescendantsOf<T>(Element root)
		where T : Element =>
#if AVALONIA
		root.GetVisualDescendants().OfType<T>();
#else
		TestHost.FindVisualDescendants<T>(root);
#endif

	// The nearest border above a part, which is the frame that the template draws around it.
	private static Border FrameOf(Control part)
	{
#if AVALONIA
		return part.GetVisualAncestors().OfType<Border>().First();
#else
		DependencyObject? parent = VisualTreeHelper.GetParent(part);

		while (parent is not Border and not null)
			parent = VisualTreeHelper.GetParent(parent);

		return (Border)parent!;
#endif
	}

	private static Point PositionIn(Element element, Element ancestor) =>
#if AVALONIA
		element.TranslatePoint(new Point(0.0, 0.0), ancestor)!.Value;
#else
		element.TranslatePoint(new Point(0.0, 0.0), ancestor);
#endif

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

	private static Path IconOf(Control part) => (Path)((ContentControl)part).Content!;

	private static object GeometryOf(FindBar bar, string keyName)
	{
		object key = typeof(EditorResourceKeys).GetProperty(keyName, BindingFlags.Public | BindingFlags.Static)!.GetValue(null)!;

#if AVALONIA
		return bar.TryFindResource(key, bar.ActualThemeVariant, out object? value) ? value! : throw new InvalidOperationException($"The key {keyName} resolves to nothing.");
#else
		return bar.FindResource(key);
#endif
	}

	private static string? TooltipOf(Control part) =>
#if AVALONIA
		ToolTip.GetTip(part) as string;
#else
		part.ToolTip as string;
#endif

	private static void Click(Control element) => element.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

	private static void CloseMenu(ContextMenu menu) =>
#if AVALONIA
		menu.Close();
#else
		menu.IsOpen = false;
#endif

	// Opens the menu of the split button, chooses the item at an index and closes the menu.
	private static void ChooseFromMenu(FindBar bar, int index)
	{
		Click(PartOf(bar, FindBar.NextMenuPartName));

		ContextMenu menu = bar.ActiveMenu!;

		menu.Items.OfType<MenuItem>().ElementAt(index).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
		CloseMenu(menu);
		Settle();
	}

	private static void AssertArrowStepsForward(FindBar bar)
	{
		Control next = PartOf(bar, FindBar.NextPartName);

		Assert.IsFalse(bar.StepsBackward);
		Assert.AreSame(GeometryOf(bar, nameof(EditorResourceKeys.FindBarNextIconGeometry)), IconOf(next).Data);
		Assert.AreEqual("Find Next", AutomationProperties.GetName(next));
		Assert.AreEqual("Find Next (F3)", TooltipOf(next));
	}

	private static void AssertArrowStepsBackward(FindBar bar)
	{
		Control next = PartOf(bar, FindBar.NextPartName);

		Assert.IsTrue(bar.StepsBackward);
		Assert.AreSame(GeometryOf(bar, nameof(EditorResourceKeys.FindBarPreviousIconGeometry)), IconOf(next).Data);
		Assert.AreEqual("Find Previous", AutomationProperties.GetName(next));
		Assert.AreEqual("Find Previous (Shift+F3)", TooltipOf(next));
	}

	[TestMethod]
	public void SplitButton_HasOneFrameAroundBothHalves_AndADividerBetweenThem()
	{
		(FindBar bar, _, HostWindow window) = Show();

		using (window)
		{
			Control next = PartOf(bar, FindBar.NextPartName);
			Control menu = PartOf(bar, FindBar.NextMenuPartName);
			Control close = PartOf(bar, FindBar.ClosePartName);
			Border frame = FrameOf(next);

			Assert.AreSame(frame, FrameOf(menu), "The two halves share one frame element.");
			Assert.AreNotSame(frame, FrameOf(close), "The close button is no part of it.");
			Assert.AreEqual(1.0, frame.BorderThickness.Left);
			Assert.AreEqual(1.0, frame.BorderThickness.Top);
			Assert.AreEqual(1.0, frame.BorderThickness.Right);
			Assert.AreEqual(1.0, frame.BorderThickness.Bottom);
			Assert.IsNotNull(frame.BorderBrush);

			Point frameAt = PositionIn(frame, bar);
			Point nextAt = PositionIn(next, bar);
			Point menuAt = PositionIn(menu, bar);

			Assert.AreEqual(frameAt.X + 1.0, nextAt.X, "The first half starts inside the border.");
			Assert.AreEqual(frameAt.Y + 1.0, nextAt.Y);
			Assert.AreEqual(nextAt.Y, menuAt.Y, "The halves are as high as each other.");
			Assert.AreEqual(HeightOf(next), HeightOf(menu));
			Assert.AreEqual(frameAt.X + WidthOf(frame) - 1.0, menuAt.X + WidthOf(menu), "The second half ends inside the border.");

			Element? divider = DescendantsOf<Border>(frame).FirstOrDefault(border => WidthOf(border) == 1.0 && !ReferenceEquals(border, frame));

			Assert.IsNotNull(divider, "A thin divider sits between the halves.");
			Assert.AreEqual(nextAt.X + WidthOf(next), PositionIn(divider, bar).X, "The divider starts where the first half ends.");
			Assert.AreEqual(PositionIn(divider, bar).X + 1.0, menuAt.X, "The second half starts where the divider ends.");
		}
	}

	[TestMethod]
	public void Arrow_FollowsTheLastStepOfTheMenu_InItsGeometryItsNameAndItsTooltip()
	{
		(FindBar bar, _, HostWindow window) = Show();

		using (window)
		{
			Control next = PartOf(bar, FindBar.NextPartName);

			AssertArrowStepsForward(bar);

			ChooseFromMenu(bar, index: 1);

			AssertArrowStepsBackward(bar);

			int before = bar.Controller.CurrentIndex;

			Click(next);
			Settle();

			Assert.AreEqual((before + 2) % 3, bar.Controller.CurrentIndex, "The arrow repeats Find Previous.");
			AssertArrowStepsBackward(bar);

			ChooseFromMenu(bar, index: 0);

			AssertArrowStepsForward(bar);

			before = bar.Controller.CurrentIndex;

			Click(next);
			Settle();

			Assert.AreEqual((before + 1) % 3, bar.Controller.CurrentIndex, "The arrow finds the next match again.");
		}
	}

	[TestMethod]
	public void Arrow_FollowsTheCallsThatStep_AndStartsForwardWhenTheBarOpens()
	{
		(FindBar bar, _, HostWindow window) = Show();

		using (window)
		{
			Assert.IsTrue(bar.FindPrevious());
			Settle();

			AssertArrowStepsBackward(bar);

			Assert.IsTrue(bar.FindNext());
			Settle();

			AssertArrowStepsForward(bar);

			Assert.IsTrue(bar.FindPrevious());
			bar.Close();
			bar.Open(showReplace: false);
			Settle();

			AssertArrowStepsForward(bar);
		}
	}

	[TestMethod]
	public void Arrow_OfABarThatTheHostOpensForABackwardSearch_StepsBackward()
	{
		(FindBar bar, _, HostWindow window) = Show();

		using (window)
		{
			bar.Open(bar.State, fromEnd: true, focusQueryBox: false);
			Settle();

			AssertArrowStepsBackward(bar);

			bar.Open(bar.State, fromEnd: false, focusQueryBox: false);
			Settle();

			AssertArrowStepsForward(bar);
		}
	}

	[TestMethod]
	public void Enter_InTheQueryBox_StepsInTheDirectionOfTheArrow_AndF3GoesForward()
	{
		(FindBar bar, _, HostWindow window) = Show();

		using (window)
		{
			Control box = PartOf(bar, FindBar.FindInputPartName);

			ChooseFromMenu(bar, index: 1);

			int before = bar.Controller.CurrentIndex;

			Assert.IsTrue(TestKeyEvents.RaiseKeyDown(box, Key.Enter));
			Settle();

			Assert.AreEqual((before + 2) % 3, bar.Controller.CurrentIndex, "Enter repeats Find Previous while the arrow shows it.");
			AssertArrowStepsBackward(bar);

			Assert.IsTrue(TestKeyEvents.RaiseKeyDown(box, Key.F3));
			Settle();

			Assert.AreEqual(before, bar.Controller.CurrentIndex, "F3 always finds the next match.");
			AssertArrowStepsForward(bar);

			Assert.IsTrue(TestKeyEvents.RaiseKeyDown(box, Key.Enter));
			Settle();

			Assert.AreEqual((before + 1) % 3, bar.Controller.CurrentIndex, "Enter finds the next match again once the arrow shows it.");
			AssertArrowStepsForward(bar);
		}
	}

#if AVALONIA
	[TestMethod]
	public void Shift_WithEnterAndF3_AlwaysStepsBackward_AndSetsTheArrow()
	{
		(FindBar bar, _, HostWindow window) = Show();

		using (window)
		{
			Control box = PartOf(bar, FindBar.FindInputPartName);
			int before = bar.Controller.CurrentIndex;

			Assert.IsTrue(TestKeyEvents.RaiseKeyDown(box, Key.Enter, KeyModifiers.Shift));
			Settle();

			Assert.AreEqual((before + 2) % 3, bar.Controller.CurrentIndex);
			AssertArrowStepsBackward(bar);

			Assert.IsTrue(TestKeyEvents.RaiseKeyDown(box, Key.Enter, KeyModifiers.Shift));
			Settle();

			Assert.AreEqual((before + 1) % 3, bar.Controller.CurrentIndex, "Shift+Enter goes back whatever the arrow shows.");
			AssertArrowStepsBackward(bar);

			Assert.IsTrue(TestKeyEvents.RaiseKeyDown(box, Key.F3));
			Settle();

			AssertArrowStepsForward(bar);

			Assert.IsTrue(TestKeyEvents.RaiseKeyDown(box, Key.Enter, KeyModifiers.Shift));
			Settle();

			AssertArrowStepsBackward(bar);

			Assert.IsTrue(TestKeyEvents.RaiseKeyDown(box, Key.F3, KeyModifiers.Shift));
			Settle();

			AssertArrowStepsBackward(bar);
		}
	}
#endif

	[TestMethod]
	public void SplitHalves_HaveNoRingOfTheirOwn_SoAHoverFillsThemUpToTheFrameAndTheDivider()
	{
		(FindBar bar, _, HostWindow window) = Show();

		using (window)
		{
			foreach (string name in new[] { FindBar.NextPartName, FindBar.NextMenuPartName })
			{
				Control half = PartOf(bar, name);
				Border chrome = DescendantsOf<Border>(half).First();

				Assert.AreEqual(0.0, chrome.BorderThickness.Left + chrome.BorderThickness.Top + chrome.BorderThickness.Right + chrome.BorderThickness.Bottom, name);
				Assert.AreEqual(WidthOf(half), WidthOf(chrome), 0.01, name);
				Assert.AreEqual(HeightOf(half), HeightOf(chrome), 0.01, name);
			}
		}
	}

#if AVALONIA
	[TestMethod]
	public void KeyboardFocus_OfTheMainPartOfTheSplitButton_ColorsTheSharedFrame_AndAPointerFocusDoesNot()
	{
		(FindBar bar, _, HostWindow window) = Show();

		using (window)
		{
			Control next = PartOf(bar, FindBar.NextPartName);
			Control box = PartOf(bar, FindBar.FindInputPartName);
			Border frame = FrameOf(next);
			Border chrome = DescendantsOf<Border>(next).First();
			Color rest = ((SolidColorBrush)frame.BorderBrush!).Color;
			Color focused = ((SolidColorBrush)GeometryOf(bar, nameof(EditorResourceKeys.FindBarButtonBorderBrushFocused))).Color;

			Assert.AreNotEqual(rest, focused, "The two keys differ, so the frame tells the states apart.");

			// A click or a touch moves the focus to the half and shows no border.
			Assert.IsTrue(next.Focus(NavigationMethod.Pointer));
			Settle();

			Assert.IsTrue(next.IsKeyboardFocusWithin);
			Assert.IsFalse(next.Classes.Contains(":focus-visible"));
			Assert.AreEqual(rest, ((SolidColorBrush)frame.BorderBrush!).Color, "A pointer focus leaves the frame at rest.");

			// The keyboard colors the whole frame and draws no ring of its own inside it.
			Assert.IsTrue(box.Focus(NavigationMethod.Pointer));
			Assert.IsTrue(next.Focus(NavigationMethod.Tab));
			Settle();

			Assert.IsTrue(next.Classes.Contains(":focus-visible"));
			Assert.AreEqual(focused, ((SolidColorBrush)frame.BorderBrush!).Color);
			Assert.AreEqual(0.0, chrome.BorderThickness.Left + chrome.BorderThickness.Top + chrome.BorderThickness.Right + chrome.BorderThickness.Bottom);
			Assert.AreEqual(1.0, frame.BorderThickness.Left);

			Assert.IsTrue(box.Focus(NavigationMethod.Tab));
			Settle();

			Assert.AreEqual(rest, ((SolidColorBrush)frame.BorderBrush!).Color, "The frame returns to rest when the half loses the focus.");

			// The arrow keys are the keyboard too.
			Assert.IsTrue(next.Focus(NavigationMethod.Directional));
			Settle();

			Assert.AreEqual(focused, ((SolidColorBrush)frame.BorderBrush!).Color);
		}
	}
#endif

#if !AVALONIA
	[TestMethod]
	public void KeyboardFocus_OfTheMainPartOfTheSplitButton_ColorsTheSharedFrame()
	{
		(FindBar bar, _, HostWindow window) = Show();

		using (window)
		{
			Control next = PartOf(bar, FindBar.NextPartName);
			Border frame = FrameOf(next);
			Color rest = ((SolidColorBrush)frame.BorderBrush).Color;

			FindBar.SetShowsFocusBorder(next, true);
			Settle();

			Assert.AreEqual(((SolidColorBrush)bar.FindResource(EditorResourceKeys.FindBarButtonBorderBrushFocused)).Color, ((SolidColorBrush)frame.BorderBrush).Color);
			Assert.IsNull(next.FocusVisualStyle, "The frame is the focus cue, so the half draws none.");

			FindBar.SetShowsFocusBorder(next, false);
			Settle();

			Assert.AreEqual(rest, ((SolidColorBrush)frame.BorderBrush).Color);
		}
	}
#endif

	[TestMethod]
	public void MenuItems_EachDrawAnIconOfTheirOwnKey()
	{
		(FindBar bar, _, HostWindow window) = Show();

		using (window)
		{
			Click(PartOf(bar, FindBar.NextMenuPartName));

			ContextMenu menu = bar.ActiveMenu!;
			MenuItem[] items = [.. menu.Items.OfType<MenuItem>()];

			string[] keys =
			[
				nameof(EditorResourceKeys.FindBarNextIconGeometry),
				nameof(EditorResourceKeys.FindBarPreviousIconGeometry),
				nameof(EditorResourceKeys.FindBarFindAllIconGeometry),
			];

			Assert.HasCount(keys.Length, items);

			for (int index = 0; index < keys.Length; index++)
			{
				var icon = items[index].Icon as Path;

				Assert.IsNotNull(icon, $"Item {index} has an icon.");
				Assert.AreSame(GeometryOf(bar, keys[index]), icon.Data);
				Assert.IsNotNull(icon.Stroke, "The icon is a stroke in the foreground of its item.");
				Assert.IsNull(icon.Fill);
			}

			CloseMenu(menu);
		}
	}
}
