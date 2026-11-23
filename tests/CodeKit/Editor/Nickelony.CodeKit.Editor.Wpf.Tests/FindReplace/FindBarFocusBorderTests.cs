using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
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
	private const int WindowMessageKeyDown = 0x0100;
	private const int WindowMessageKeyUp = 0x0101;
	private const int VirtualKeyTab = 0x09;

	// The repeat count of one and the scan code of the Tab key, which WPF reads to tell a key press from a synthesized one.
	private const int TabKeyDownLParam = 0x000F0001;
	private const int TabKeyUpLParam = unchecked((int)0xC00F0001);

	private static readonly PropertyInfo? s_mostRecentInputDevice = typeof(InputManager).GetProperty(
		nameof(InputManager.MostRecentInputDevice),
		BindingFlags.Instance | BindingFlags.Public
	);

	[DllImport("user32.dll", EntryPoint = "PostMessageW")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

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

	// A Tab that reaches the window as the input messages of the keyboard, so WPF itself moves the focus and notes the keyboard as the device.
	private static void PostTab(Window window)
	{
		IntPtr handle = new WindowInteropHelper(window).Handle;

		Assert.IsTrue(PostMessage(hWnd: handle, msg: WindowMessageKeyDown, wParam: VirtualKeyTab, lParam: TabKeyDownLParam));
		Assert.IsTrue(PostMessage(hWnd: handle, msg: WindowMessageKeyUp, wParam: VirtualKeyTab, lParam: TabKeyUpLParam));
	}

	private static ButtonBase TabToAButton(Window window, TextBox queryBox)
	{
		_ = Keyboard.Focus(queryBox);
		DispatcherTestHelpers.PumpUntil(() => queryBox.IsKeyboardFocused);

		IInputElement? previous = Keyboard.FocusedElement;

		for (int attempt = 0; attempt < 10; attempt++)
		{
			PostTab(window);

			DispatcherTestHelpers.PumpUntil(() => !ReferenceEquals(Keyboard.FocusedElement, previous));

			previous = Keyboard.FocusedElement;

			if (previous is ButtonBase button)
				return button;
		}

		throw new AssertFailedException("Ten Tab presses from the find box did not reach a button of the bar.");
	}

	// A click moves the focus through the mouse device, and a posted mouse message does not focus a button of a window that is not in the
	// foreground, so the test names the mouse as the last device that the input manager saw, which is what a click leaves behind. The caller
	// puts the earlier device back, so the input manager of the thread is as the test found it.
	private static void NoteAsTheRecentDevice(InputDevice? device)
	{
		MethodInfo? setter = s_mostRecentInputDevice?.GetSetMethod(nonPublic: true);

		Assert.IsNotNull(setter, "WPF no longer lets the test set the most recent input device.");

		_ = setter.Invoke(InputManager.Current, [device]);
	}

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

	[TestCategory(TestCategories.InteractiveWindow)]
	[TestMethod]
	public void ATabThatMovesTheFocusFromTheQueryBox_DrawsTheFocusBorderOnTheButton_AndAFocusAfterAClickDoesNot()
	{
		var bar = new FindBar(TestHost.CreateEditor("foo"));

		using HostWindow window = TestHost.ShowInHostWindow(bar);

		TestWindowActivation.Activate(window);

		bar.Open(showReplace: false);
		DispatcherTestHelpers.PumpUntilIdle();

		TextBox queryBox = bar.FindBoxPart ?? throw new AssertFailedException("The open bar has no query box.");
		ButtonBase focused = TabToAButton(window, queryBox);

		Assert.IsTrue(FindBar.GetShowsFocusBorder(focused), "The keyboard moved the focus, so the button shows its border.");

		var chrome = (Border)focused.Template.FindName("Chrome", focused);

		Assert.AreEqual(
			((SolidColorBrush)bar.FindResource(EditorResourceKeys.FindBarButtonBorderBrushFocused)).Color,
			((SolidColorBrush)chrome.BorderBrush).Color
		);

		_ = Keyboard.Focus(queryBox);
		DispatcherTestHelpers.PumpUntil(() => !FindBar.GetShowsFocusBorder(focused));

		InputDevice? keyboardDevice = InputManager.Current.MostRecentInputDevice;

		NoteAsTheRecentDevice(Mouse.PrimaryDevice);

		try
		{
			_ = Keyboard.Focus(focused);
			DispatcherTestHelpers.PumpUntil(() => focused.IsKeyboardFocused);

			Assert.IsFalse(FindBar.GetShowsFocusBorder(focused), "A focus that follows a click leaves no border behind.");
			Assert.AreEqual(Colors.Transparent, ((SolidColorBrush)chrome.BorderBrush).Color);
		}
		finally
		{
			NoteAsTheRecentDevice(keyboardDevice);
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
