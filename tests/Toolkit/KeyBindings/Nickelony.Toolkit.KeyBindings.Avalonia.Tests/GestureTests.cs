using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Nickelony.Testing;
using Nickelony.Toolkit.KeyBindings.Testing;
using static Nickelony.Toolkit.KeyBindings.Testing.KeyBindingTestHelpers;
using AvaloniaKeyModifiers = Avalonia.Input.KeyModifiers;

namespace Nickelony.Toolkit.KeyBindings.Avalonia.Tests;

/// <summary>Pins how Avalonia pointer presses and modifier keys reach the key bindings as gestures.</summary>
[TestClass]
public sealed class GestureTests
{
	private static readonly Point s_inside = new(40, 40);

	// Shows a window, raises each press through the pointer device as the platform does, and converts it where the host would.
	private static List<KeyStroke?> Press(Action<Window> raise)
	{
		var strokes = new List<KeyStroke?>();

		AvaloniaToolkitTestHost.Run(() =>
		{
			var window = new Window
			{
				Content = new Border { Width = 200, Height = 200 },
				Width = 200,
				Height = 200,
			};

			window.AddHandler(InputElement.PointerPressedEvent, (_, e) => strokes.Add(e.ToKeyStroke()), RoutingStrategies.Tunnel);
			window.Show();

			raise(window);

			window.Close();
		});

		return strokes;
	}

	[TestMethod]
	[DataRow(MouseButton.Left, RawInputModifiers.Control, KeyCode.MouseLeft, KeyModifiers.Control)]
	[DataRow(MouseButton.Left, RawInputModifiers.Control | RawInputModifiers.Alt, KeyCode.MouseLeft, KeyModifiers.Control | KeyModifiers.Alt)]
	[DataRow(MouseButton.Middle, RawInputModifiers.None, KeyCode.MouseMiddle, KeyModifiers.None)]
	[DataRow(MouseButton.Right, RawInputModifiers.Shift, KeyCode.MouseRight, KeyModifiers.Shift)]
	[DataRow(MouseButton.XButton1, RawInputModifiers.None, KeyCode.MouseBack, KeyModifiers.None)]
	[DataRow(MouseButton.XButton2, RawInputModifiers.Meta, KeyCode.MouseForward, KeyModifiers.Meta)]
	public void ToKeyStroke_APointerPress_NamesTheButtonAndTheModifiers(
		MouseButton button,
		RawInputModifiers raw,
		KeyCode key,
		KeyModifiers modifiers
	)
	{
		List<KeyStroke?> strokes = Press(window => window.MouseDown(s_inside, button, raw));
		Assert.AreEqual(new KeyStroke(key, modifiers), strokes.Single());
	}

	[TestMethod]
	public void ToKeyStroke_TheSecondPressOfAQuickLeftDoubleClick_IsTheDoubleClick()
	{
		List<KeyStroke?> strokes = Press(window =>
		{
			window.MouseDown(s_inside, MouseButton.Left);
			window.MouseUp(s_inside, MouseButton.Left);
			window.MouseDown(s_inside, MouseButton.Left);
			window.MouseUp(s_inside, MouseButton.Left);
		});

		Assert.AreSequenceEqual(
			[new KeyStroke(KeyCode.MouseLeft, KeyModifiers.None), new KeyStroke(KeyCode.MouseLeftDouble, KeyModifiers.None)],
			strokes.Select(stroke => stroke!.Value)
		);
	}

	[TestMethod]
	public void ToKeyStroke_NullEvent_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => PointerPressedEventArgsExtensions.ToKeyStroke(null!));

	[TestMethod]
	public void HandlePointerPressed_ABoundGesture_RunsItsCommandAndReportsDispatched()
	{
		KeyBindingService service = CreateService(CreateOverrides(TestCommand.Save, ("MouseMiddle", (int)KeyModifiers.None)));

		(KeyBindingDispatcher dispatcher, List<string> ran, _) = CreateDispatcher(service);
		var outcomes = new List<KeyStrokeDispatchOutcome>();

		AvaloniaToolkitTestHost.Run(() =>
		{
			var window = new Window
			{
				Content = new Border { Width = 200, Height = 200 },
				Width = 200,
				Height = 200,
			};

			window.AddHandler(
				InputElement.PointerPressedEvent,
				(_, e) => outcomes.Add(dispatcher.HandlePointerPressed(e, null)),
				RoutingStrategies.Tunnel
			);

			window.Show();

			window.MouseDown(s_inside, MouseButton.Middle);
			window.MouseDown(s_inside, MouseButton.Right);

			window.Close();
		});

		Assert.AreSequenceEqual([KeyStrokeDispatchOutcome.Dispatched, KeyStrokeDispatchOutcome.NotHandled], outcomes);
		Assert.AreSequenceEqual([TestCommand.Save], ran);
	}

	[TestMethod]
	public void HandlePointerPressed_AnEventAnotherHandlerMarkedHandled_IsNotDispatched()
	{
		KeyBindingService service = CreateService(CreateOverrides(TestCommand.Save, ("MouseMiddle", (int)KeyModifiers.None)));
		(KeyBindingDispatcher dispatcher, List<string> ran, _) = CreateDispatcher(service);

		AvaloniaToolkitTestHost.Run(() =>
		{
			var window = new Window
			{
				Content = new Border { Width = 200, Height = 200 },
				Width = 200,
				Height = 200,
			};

			window.AddHandler(
				InputElement.PointerPressedEvent,

				(_, e) =>
				{
					e.Handled = true;
					dispatcher.HandlePointerPressed(e, null);
				},

				RoutingStrategies.Tunnel
			);

			window.Show();

			window.MouseDown(s_inside, MouseButton.Middle);
			window.Close();
		});

		Assert.IsEmpty(ran);
	}

	[TestMethod]
	[DataRow(Key.LeftShift, AvaloniaKeyModifiers.Shift)]
	[DataRow(Key.RightShift, AvaloniaKeyModifiers.Shift)]
	[DataRow(Key.LeftCtrl, AvaloniaKeyModifiers.Control)]
	[DataRow(Key.RightCtrl, AvaloniaKeyModifiers.Control)]
	[DataRow(Key.LeftAlt, AvaloniaKeyModifiers.Alt)]
	[DataRow(Key.RightAlt, AvaloniaKeyModifiers.Alt)]
	[DataRow(Key.LWin, AvaloniaKeyModifiers.Meta)]
	[DataRow(Key.RWin, AvaloniaKeyModifiers.Meta)]
	public void ToModifier_ARightOrLeftModifierKey_IsTheModifier(Key key, AvaloniaKeyModifiers expected)
	{
		KeyModifiers? modifier = KeyCodeConversion.ToModifier(key);
		Assert.AreEqual(KeyCodeConversion.ToKeyModifiers(expected), modifier);
	}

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
		detector.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.A, AvaloniaKeyModifiers.Shift));

		Assert.IsNull(detector.HandleKeyUp(TestKeyEvents.CreateKeyDown(Key.A, AvaloniaKeyModifiers.Shift)));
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
	public void TheDetector_AControlReleaseTheWindowNeverSaw_DoesNotBreakTheNextDoubleTap()
	{
		var detector = new ModifierDoubleTapDetector();

		// Control+G opens a popup that takes the keyboard, so the release of Control never reaches the detector.
		detector.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.LeftCtrl, AvaloniaKeyModifiers.Control));

		detector.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.LeftShift, AvaloniaKeyModifiers.Shift));

		Assert.IsNull(detector.HandleKeyUp(TestKeyEvents.CreateKeyDown(Key.LeftShift)));

		detector.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.LeftShift, AvaloniaKeyModifiers.Shift));

		Assert.AreEqual(new KeyStroke(KeyCode.ShiftDoubleTap, KeyModifiers.None), detector.HandleKeyUp(TestKeyEvents.CreateKeyDown(Key.LeftShift)));
	}
}
