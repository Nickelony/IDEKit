using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Nickelony.CodeKit.Editor.Wpf.FindReplace;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

/// <summary>
/// Covers the focus border of the find bar buttons: a button shows it when the keyboard moved the focus to it, and not
/// after a click, which is what the <c>:focus-visible</c> pseudo-class gives the Avalonia buttons.
/// </summary>
[STATestClass]
public sealed class FindBarFocusBorderTests
{
	private static ToggleButton ToggleOf(FindBar bar, string name)
	{
		var toggle = (ToggleButton)bar.Template.FindName(name, bar);

		toggle.ApplyTemplate();

		return toggle;
	}

	private static Color BorderOf(ToggleButton toggle) => ((SolidColorBrush)((Border)toggle.Template.FindName("Chrome", toggle)).BorderBrush).Color;

	private static void RaiseFocusChange(ToggleButton toggle, RoutedEvent routedEvent, ToggleButton? oldFocus, ToggleButton? newFocus) =>
		toggle.RaiseEvent(
			new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, Environment.TickCount, oldFocus, newFocus) { RoutedEvent = routedEvent }
		);

	[TestMethod]
	public void ShowsFocusBorderAfter_OnlyTheKeyboard_ShowsIt()
	{
		Assert.IsTrue(FindBar.ShowsFocusBorderAfter(Keyboard.PrimaryDevice));
		Assert.IsFalse(FindBar.ShowsFocusBorderAfter(Mouse.PrimaryDevice));
		Assert.IsFalse(FindBar.ShowsFocusBorderAfter(null));
	}

	[TestMethod]
	public void AButtonThatTheKeyboardFocused_DrawsTheFocusBorder_AndLosesItWithTheFocus()
	{
		var bar = new FindBar(TestHost.CreateEditor("foo"));

		using (TestHost.Realize(bar))
		{
			ToggleButton toggle = ToggleOf(bar, FindBar.ReplaceTogglePartName);

			Assert.AreEqual(Colors.Transparent, BorderOf(toggle));

			FindBar.SetShowsFocusBorder(toggle, true);

			Assert.AreEqual(((SolidColorBrush)bar.FindResource(EditorResourceKeys.FindBarButtonBorderBrushFocused)).Color, BorderOf(toggle));

			RaiseFocusChange(toggle, Keyboard.LostKeyboardFocusEvent, oldFocus: toggle, newFocus: null);

			Assert.IsFalse(FindBar.GetShowsFocusBorder(toggle));
			Assert.AreEqual(Colors.Transparent, BorderOf(toggle));
		}
	}

	[TestMethod]
	public void AButtonThatAClickFocused_DrawsNoFocusBorder()
	{
		var bar = new FindBar(TestHost.CreateEditor("foo"));

		using (TestHost.Realize(bar))
		{
			ToggleButton toggle = ToggleOf(bar, FindBar.MatchCasePartName);

			// No keyboard input has reached the test thread, so the last device that the input manager knows is not the keyboard.
			RaiseFocusChange(toggle, Keyboard.GotKeyboardFocusEvent, oldFocus: null, newFocus: toggle);

			Assert.IsFalse(FindBar.GetShowsFocusBorder(toggle));
			Assert.AreEqual(Colors.Transparent, BorderOf(toggle));
		}
	}
}
