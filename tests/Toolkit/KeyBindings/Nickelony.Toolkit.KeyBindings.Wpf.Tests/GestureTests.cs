using System.Globalization;
using System.Reflection;
using System.Windows.Input;
using Nickelony.Toolkit.KeyBindings.Testing;
using static Nickelony.Toolkit.KeyBindings.Testing.KeyBindingTestHelpers;

namespace Nickelony.Toolkit.KeyBindings.Wpf.Tests;

/// <summary>Pins how WPF mouse presses and modifier keys reach the key bindings as gestures.</summary>
[STATestClass]
public sealed class GestureTests
{
	// A press the framework raised has a click count that the constructor cannot set, so the test sets it as the input manager does.
	private static MouseButtonEventArgs CreatePress(MouseButton button, int clickCount = 1)
	{
		var press = new MouseButtonEventArgs(Mouse.PrimaryDevice, timestamp: 0, button) { RoutedEvent = Mouse.MouseDownEvent };

		typeof(MouseButtonEventArgs)
			.GetProperty(nameof(MouseButtonEventArgs.ClickCount), BindingFlags.Instance | BindingFlags.Public)!
			.SetValue(press, clickCount);

		return press;
	}

	[TestMethod]
	[DataRow(MouseButton.Left, 1, KeyCode.MouseLeft)]
	[DataRow(MouseButton.Left, 2, KeyCode.MouseLeftDouble)]
	[DataRow(MouseButton.Middle, 1, KeyCode.MouseMiddle)]
	[DataRow(MouseButton.Middle, 2, KeyCode.MouseMiddle)]
	[DataRow(MouseButton.Right, 1, KeyCode.MouseRight)]
	[DataRow(MouseButton.XButton1, 1, KeyCode.MouseBack)]
	[DataRow(MouseButton.XButton2, 1, KeyCode.MouseForward)]
	public void ToKeyStroke_AMousePress_NamesTheButton(MouseButton button, int clickCount, KeyCode expected)
	{
		var stroke = CreatePress(button, clickCount).ToKeyStroke();
		Assert.AreEqual(new KeyStroke(expected, KeyModifiers.None), stroke);
	}

	[TestMethod]
	public void ToKeyStroke_ThirdClickOfTheLeftButton_IsNoGesture() => Assert.IsNull(CreatePress(MouseButton.Left, 3).ToKeyStroke());

	[TestMethod]
	public void ToKeyStroke_NullEvent_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => MouseButtonEventArgsExtensions.ToKeyStroke(null!));

	[TestMethod]
	public void HandleMouseDown_ABoundGesture_RunsItsCommandAndReportsDispatched()
	{
		KeyBindingService service = CreateService(CreateOverrides(TestCommand.Save, ("MouseMiddle", (int)KeyModifiers.None)));
		(KeyBindingDispatcher dispatcher, List<string> ran, _) = CreateDispatcher(service);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.HandleMouseDown(CreatePress(MouseButton.Middle), null));
		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.HandleMouseDown(CreatePress(MouseButton.Right), null));
		Assert.AreSequenceEqual([TestCommand.Save], ran);
	}

	[TestMethod]
	public void HandleMouseDown_AnEventAnotherHandlerMarkedHandled_IsNotDispatched()
	{
		KeyBindingService service = CreateService(CreateOverrides(TestCommand.Save, ("MouseMiddle", (int)KeyModifiers.None)));
		(KeyBindingDispatcher dispatcher, List<string> ran, _) = CreateDispatcher(service);

		MouseButtonEventArgs press = CreatePress(MouseButton.Middle);
		press.Handled = true;

		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.HandleMouseDown(press, null));
		Assert.IsEmpty(ran);
	}

	[TestMethod]
	public void HandleMouseDown_RejectsNullArguments()
	{
		(KeyBindingDispatcher dispatcher, _, _) = CreateDispatcher();

		Assert.ThrowsExactly<ArgumentNullException>(() => dispatcher.HandleMouseDown(null!, null));

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			KeyBindingDispatcherExtensions.HandleMouseDown(null!, CreatePress(MouseButton.Middle), null)
		);
	}

	[TestMethod]
	[DataRow(Key.LeftShift, KeyModifiers.Shift)]
	[DataRow(Key.RightShift, KeyModifiers.Shift)]
	[DataRow(Key.LeftCtrl, KeyModifiers.Control)]
	[DataRow(Key.RightCtrl, KeyModifiers.Control)]
	[DataRow(Key.LeftAlt, KeyModifiers.Alt)]
	[DataRow(Key.RightAlt, KeyModifiers.Alt)]
	[DataRow(Key.LWin, KeyModifiers.Meta)]
	[DataRow(Key.RWin, KeyModifiers.Meta)]
	public void ToModifier_ALeftOrRightModifierKey_IsTheModifier(Key key, KeyModifiers expected) =>
		Assert.AreEqual(expected, KeyCodeConversion.ToModifier(key));

	[TestMethod]
	public void ToModifier_AnyOtherKey_IsNull()
	{
		Assert.IsNull(KeyCodeConversion.ToModifier(Key.S));
		Assert.IsNull(KeyCodeConversion.ToModifier(Key.CapsLock));
	}

	[TestMethod]
	public void TheDetector_TwoCleanTapsOfShiftFromKeyEvents_GiveTheDoubleTapStroke()
	{
		var detector = new ModifierDoubleTapDetector();

		detector.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.LeftShift));

		Assert.IsNull(detector.HandleKeyUp(TestKeyEvents.CreateKeyDown(Key.LeftShift)));

		detector.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.RightShift));

		Assert.AreEqual(new KeyStroke(KeyCode.ShiftDoubleTap, KeyModifiers.None), detector.HandleKeyUp(TestKeyEvents.CreateKeyDown(Key.RightShift)));
	}

	[TestMethod]
	public void TheDetector_ALetterTypedUnderShift_IsNoTap()
	{
		var detector = new ModifierDoubleTapDetector();

		detector.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.LeftShift));
		detector.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.A, Key.LeftShift));

		Assert.IsNull(detector.HandleKeyUp(TestKeyEvents.CreateKeyDown(Key.A, Key.LeftShift)));
		Assert.IsNull(detector.HandleKeyUp(TestKeyEvents.CreateKeyDown(Key.LeftShift)));

		detector.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.LeftShift));

		Assert.IsNull(detector.HandleKeyUp(TestKeyEvents.CreateKeyDown(Key.LeftShift)), "Only one clean tap came, so it is the first of a pair.");
	}

	[TestMethod]
	public void TheDetectorExtensions_RejectNullArguments()
	{
		var detector = new ModifierDoubleTapDetector();

		Assert.ThrowsExactly<ArgumentNullException>(() => detector.HandleKeyDown(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => detector.HandleKeyUp(null!));

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			ModifierDoubleTapDetectorExtensions.HandleKeyDown(null!, TestKeyEvents.CreateKeyDown(Key.A))
		);

		Assert.ThrowsExactly<ArgumentNullException>(() => ModifierDoubleTapDetectorExtensions.HandleKeyUp(null!, TestKeyEvents.CreateKeyDown(Key.A)));
	}

	[TestMethod]
	public void TheGestureDisplayFormatter_RendersAGestureWithTheWindowsText()
	{
		var formatter = new KeyGestureDisplayTextFormatter(CultureInfo.InvariantCulture);

		Assert.AreEqual("Ctrl+Click", formatter.GetDisplayText(new KeyStroke(KeyCode.MouseLeft, KeyModifiers.Control)));
		Assert.AreEqual("Double Shift", formatter.GetDisplayText(new KeyStroke(KeyCode.ShiftDoubleTap, KeyModifiers.None)));
	}

	[TestMethod]
	public void TheDetector_AControlReleaseTheWindowNeverSaw_DoesNotBreakTheNextDoubleTap()
	{
		var detector = new ModifierDoubleTapDetector();

		// Control+G opens a popup that takes the keyboard, so the release of Control never reaches the detector.
		detector.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.LeftCtrl));

		detector.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.LeftShift));

		Assert.IsNull(detector.HandleKeyUp(TestKeyEvents.CreateKeyDown(Key.LeftShift)));

		detector.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.LeftShift));

		Assert.AreEqual(new KeyStroke(KeyCode.ShiftDoubleTap, KeyModifiers.None), detector.HandleKeyUp(TestKeyEvents.CreateKeyDown(Key.LeftShift)));
	}
}
