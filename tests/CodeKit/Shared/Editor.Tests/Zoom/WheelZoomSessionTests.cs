using Nickelony.CodeKit.Editor.Zoom;
#if AVALONIA
using Avalonia;
using Avalonia.Input;
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia.Zoom;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf.Zoom;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

[STATestClass]
public sealed class WheelZoomSessionTests
{
	// The delta that one notch of the wheel reports in the engine.
#if AVALONIA
	private const double Notch = 1.0;
#else
	private const double Notch = 120.0;
#endif // AVALONIA

	private static TextEditor CreateEditor(double fontSize)
	{
		TextEditor editor = TestHost.CreateEditor("a");
		editor.FontSize = fontSize;

		return editor;
	}

	[TestMethod]
	public void ZoomBy_AWholeNotchTowardTheUser_MakesTheFontOneStepSmaller()
	{
		TextEditor editor = CreateEditor(14.0);

		using var zoom = new WheelZoomSession(editor);

		Assert.IsTrue(zoom.ZoomBy(-Notch));
		Assert.AreEqual(13.0, editor.FontSize);
	}

	[TestMethod]
	public void ZoomBy_AWholeNotchAwayFromTheUser_MakesTheFontOneStepLarger()
	{
		TextEditor editor = CreateEditor(14.0);

		using var zoom = new WheelZoomSession(editor);

		Assert.IsTrue(zoom.ZoomBy(Notch));
		Assert.AreEqual(15.0, editor.FontSize);
	}

	[TestMethod]
	public void ZoomBy_SmallTrackpadDeltas_ChangeTheSizeOnlyWhenTheyAddUpToANotch()
	{
		TextEditor editor = CreateEditor(14.0);
		int raised = 0;

		using var zoom = new WheelZoomSession(editor);

		zoom.FontSizeChanged += (_, _) => raised++;

		Assert.IsFalse(zoom.ZoomBy(Notch / 4));
		Assert.IsFalse(zoom.ZoomBy(Notch / 4));
		Assert.IsFalse(zoom.ZoomBy(Notch / 4));
		Assert.AreEqual(14.0, editor.FontSize);

		Assert.IsTrue(zoom.ZoomBy(Notch / 4));
		Assert.AreEqual(15.0, editor.FontSize);
		Assert.AreEqual(1, raised);
	}

	[TestMethod]
	public void ZoomBy_AtTheBound_ChangesNothingAndRaisesNothing()
	{
		TextEditor editor = CreateEditor(16.0);
		int raised = 0;

		using var zoom = new WheelZoomSession(editor, new WheelZoomOptions { MaxFontSize = 16.0 });

		zoom.FontSizeChanged += (_, _) => raised++;

		Assert.IsFalse(zoom.ZoomBy(Notch));
		Assert.AreEqual(16.0, editor.FontSize);
		Assert.AreEqual(0, raised);
	}

	[TestMethod]
	public void ZoomBy_UsesTheStepOfTheOptions()
	{
		TextEditor editor = CreateEditor(14.0);

		using var zoom = new WheelZoomSession(editor, new WheelZoomOptions { FontSizeStep = 2.0 });

		zoom.ZoomBy(2 * Notch);

		Assert.AreEqual(18.0, editor.FontSize);
	}

#if !AVALONIA
	[TestMethod]
	public void AWheelTurnWithoutCtrl_ChangesNothingAndStaysUnhandled()
	{
		TextEditor editor = CreateEditor(14.0);

		using var zoom = new WheelZoomSession(editor);

		var wheel = new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, (int)Notch)
		{
			RoutedEvent = UIElement.PreviewMouseWheelEvent,
			Source = editor,
		};

		editor.RaiseEvent(wheel);

		Assert.AreEqual(14.0, editor.FontSize);
		Assert.IsFalse(wheel.Handled);
	}
#endif // !AVALONIA

#if AVALONIA
	[TestMethod]
	public void ACtrlWheelTurn_WhileEnabled_ZoomsAndIsHandled()
	{
		TextEditor editor = CreateEditor(14.0);

		using var zoom = new WheelZoomSession(editor);

		PointerWheelEventArgs wheel = RaiseWheel(editor, KeyModifiers.Control, Notch);

		Assert.IsTrue(wheel.Handled);
		Assert.AreEqual(15.0, editor.FontSize);
	}

	[TestMethod]
	public void ACtrlWheelTurn_WhileDisabled_ChangesNothingAndStaysUnhandled()
	{
		TextEditor editor = CreateEditor(14.0);

		using var zoom = new WheelZoomSession(editor) { IsEnabled = false };

		PointerWheelEventArgs wheel = RaiseWheel(editor, KeyModifiers.Control, Notch);

		Assert.IsFalse(wheel.Handled, "The turn stays unhandled, so the editor scrolls.");
		Assert.AreEqual(14.0, editor.FontSize);
	}

	[TestMethod]
	public void AWheelTurnWithoutCtrl_ChangesNothingAndStaysUnhandled()
	{
		TextEditor editor = CreateEditor(14.0);

		using var zoom = new WheelZoomSession(editor);

		PointerWheelEventArgs wheel = RaiseWheel(editor, KeyModifiers.None, Notch);

		Assert.IsFalse(wheel.Handled);
		Assert.AreEqual(14.0, editor.FontSize);
	}

	[TestMethod]
	public void ACtrlWheelTurn_AfterTheSessionIsDisposed_StaysUnhandled()
	{
		TextEditor editor = CreateEditor(14.0);
		var zoom = new WheelZoomSession(editor);

		zoom.Dispose();

		PointerWheelEventArgs wheel = RaiseWheel(editor, KeyModifiers.Control, Notch);

		Assert.IsFalse(wheel.Handled);
		Assert.AreEqual(14.0, editor.FontSize);
	}

	private static PointerWheelEventArgs RaiseWheel(TextEditor editor, KeyModifiers modifiers, double deltaY)
	{
		var wheel = new PointerWheelEventArgs(
			source: editor,
			pointer: new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, isPrimary: true),
			rootVisual: editor,
			rootVisualPosition: default,
			timestamp: 0UL,
			properties: new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.Other),
			modifiers: modifiers,
			delta: new Vector(0.0, deltaY)
		);

		editor.RaiseEvent(wheel);

		return wheel;
	}
#else
	[TestMethod]
	public void ACtrlWheelTurn_WhileEnabled_ZoomsAndIsHandled()
	{
		TextEditor editor = CreateEditor(14.0);

		using var zoom = new WheelZoomSession(editor);
		using var control = ControlKeyScope.Press();

		MouseWheelEventArgs wheel = RaiseWheel(editor, Notch);

		Assert.IsTrue(wheel.Handled);
		Assert.AreEqual(15.0, editor.FontSize);
	}

	[TestMethod]
	public void ACtrlWheelTurn_WhileDisabled_ChangesNothingAndStaysUnhandled()
	{
		TextEditor editor = CreateEditor(14.0);

		using var zoom = new WheelZoomSession(editor) { IsEnabled = false };
		using var control = ControlKeyScope.Press();

		MouseWheelEventArgs wheel = RaiseWheel(editor, Notch);

		Assert.IsFalse(wheel.Handled, "The turn stays unhandled, so the editor scrolls.");
		Assert.AreEqual(14.0, editor.FontSize);
	}

	private static MouseWheelEventArgs RaiseWheel(TextEditor editor, double delta)
	{
		var wheel = new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, (int)delta)
		{
			RoutedEvent = UIElement.PreviewMouseWheelEvent,
			Source = editor,
		};

		editor.RaiseEvent(wheel);

		return wheel;
	}

	// WPF reads Keyboard.Modifiers from the key state of the thread, so the scope sets that state and restores it on dispose.
	private sealed class ControlKeyScope : IDisposable
	{
		private const int VirtualKeyControl = 0x11;
		private const int VirtualKeyLeftControl = 0xA2;
		private const byte KeyDownFlag = 0x80;

		private readonly byte[] _savedState;

		private ControlKeyScope(byte[] savedState) => _savedState = savedState;

		[DllImport("user32.dll")]
		private static extern bool GetKeyboardState(byte[] keyState);

		[DllImport("user32.dll")]
		private static extern bool SetKeyboardState(byte[] keyState);

		public static ControlKeyScope Press()
		{
			var state = new byte[256];

			if (!GetKeyboardState(state))
				Assert.Inconclusive("The key state of the thread cannot be read in this session.");

			var scope = new ControlKeyScope((byte[])state.Clone());

			state[VirtualKeyControl] = KeyDownFlag;
			state[VirtualKeyLeftControl] = KeyDownFlag;

			if (!SetKeyboardState(state) || Keyboard.Modifiers != ModifierKeys.Control)
			{
				scope.Dispose();
				Assert.Inconclusive("The key state of the thread cannot be set in this session.");
			}

			return scope;
		}

		public void Dispose() => SetKeyboardState(_savedState);
	}
#endif // AVALONIA

	[TestMethod]
	public void IsEnabled_DefaultsToTrue()
	{
		using var zoom = new WheelZoomSession(CreateEditor(14.0));

		Assert.IsTrue(zoom.IsEnabled);
	}

	[TestMethod]
	public void TryZoomWheel_WithCtrlHeld_ZoomsAndConsumesTheTurn()
	{
		TextEditor editor = CreateEditor(14.0);
		int raised = 0;

		using var zoom = new WheelZoomSession(editor);

		zoom.FontSizeChanged += (_, _) => raised++;

		Assert.IsTrue(zoom.TryZoomWheel(isControlOnly: true, Notch));
		Assert.AreEqual(15.0, editor.FontSize);
		Assert.AreEqual(1, raised);
	}

	[TestMethod]
	public void TryZoomWheel_WithoutCtrl_ChangesNothingAndLeavesTheTurnToTheEditor()
	{
		TextEditor editor = CreateEditor(14.0);

		using var zoom = new WheelZoomSession(editor);

		Assert.IsFalse(zoom.TryZoomWheel(isControlOnly: false, Notch));
		Assert.AreEqual(14.0, editor.FontSize);
	}

	[TestMethod]
	public void IsEnabled_False_LeavesTheWheelToTheEditor()
	{
		TextEditor editor = CreateEditor(14.0);
		int raised = 0;

		using var zoom = new WheelZoomSession(editor) { IsEnabled = false };

		zoom.FontSizeChanged += (_, _) => raised++;

		Assert.IsFalse(zoom.TryZoomWheel(isControlOnly: true, Notch), "The turn stays unhandled, so the editor scrolls.");
		Assert.AreEqual(14.0, editor.FontSize);
		Assert.AreEqual(0, raised);
	}

	[TestMethod]
	public void IsEnabled_TurnedOffAndOn_ZoomsAgain()
	{
		TextEditor editor = CreateEditor(14.0);

		using var zoom = new WheelZoomSession(editor);

		zoom.IsEnabled = false;
		Assert.IsFalse(zoom.TryZoomWheel(isControlOnly: true, Notch));

		zoom.IsEnabled = true;
		Assert.IsTrue(zoom.TryZoomWheel(isControlOnly: true, Notch));
		Assert.AreEqual(15.0, editor.FontSize);
	}

	[TestMethod]
	public void IsEnabled_False_DoesNotCollectTheDeltasOfTheWheel()
	{
		TextEditor editor = CreateEditor(14.0);

		using var zoom = new WheelZoomSession(editor);

		Assert.IsFalse(zoom.TryZoomWheel(isControlOnly: false, Notch / 2));

		zoom.IsEnabled = false;
		Assert.IsFalse(zoom.TryZoomWheel(isControlOnly: true, Notch / 2));

		zoom.IsEnabled = true;

		// Only the half notch of the enabled turn counts, so the notch is not complete yet.
		Assert.IsTrue(zoom.TryZoomWheel(isControlOnly: true, Notch / 2));
		Assert.AreEqual(14.0, editor.FontSize);
	}

	[TestMethod]
	public void ZoomBy_WhileDisabled_StillZoomsForAHostCommand()
	{
		TextEditor editor = CreateEditor(14.0);

		using var zoom = new WheelZoomSession(editor) { IsEnabled = false };

		Assert.IsTrue(zoom.ZoomBy(Notch));
		Assert.AreEqual(15.0, editor.FontSize);
	}

	[TestMethod]
	public void ZoomIn_AndZoomOut_MoveOneStepOfTheOptionsWhateverTheEngineNotchIs()
	{
		TextEditor editor = CreateEditor(14.0);
		int raised = 0;

		using var zoom = new WheelZoomSession(editor, new WheelZoomOptions { FontSizeStep = 2.0 });

		zoom.FontSizeChanged += (_, _) => raised++;

		Assert.IsTrue(zoom.ZoomIn());
		Assert.AreEqual(16.0, editor.FontSize);

		Assert.IsTrue(zoom.ZoomOut());
		Assert.IsTrue(zoom.ZoomOut());
		Assert.AreEqual(12.0, editor.FontSize);
		Assert.AreEqual(3, raised);
	}

	[TestMethod]
	public void ZoomIn_AtTheBound_ChangesNothingAndRaisesNothing()
	{
		TextEditor editor = CreateEditor(16.0);
		int raised = 0;

		using var zoom = new WheelZoomSession(editor, new WheelZoomOptions { MaxFontSize = 16.0, MinFontSize = 16.0 });

		zoom.FontSizeChanged += (_, _) => raised++;

		Assert.IsFalse(zoom.ZoomIn());
		Assert.IsFalse(zoom.ZoomOut());
		Assert.AreEqual(16.0, editor.FontSize);
		Assert.AreEqual(0, raised);
	}

	[TestMethod]
	public void ZoomIn_WithAPendingTrackpadRemainder_LeavesTheRemainderAlone()
	{
		TextEditor editor = CreateEditor(14.0);

		using var zoom = new WheelZoomSession(editor);

		Assert.IsFalse(zoom.ZoomBy(Notch * 0.75));

		Assert.IsTrue(zoom.ZoomIn());
		Assert.AreEqual(15.0, editor.FontSize, "A step takes one step and not the pending remainder with it.");

		Assert.IsTrue(zoom.ZoomBy(Notch * 0.25), "The remainder of the turn is still waiting and completes its notch.");
		Assert.AreEqual(16.0, editor.FontSize);
	}

	[TestMethod]
	public void ZoomIn_WhileDisabled_StillZoomsForAHostCommand()
	{
		TextEditor editor = CreateEditor(14.0);

		using var zoom = new WheelZoomSession(editor) { IsEnabled = false };

		Assert.IsTrue(zoom.ZoomIn());
		Assert.AreEqual(15.0, editor.FontSize);
	}

	[TestMethod]
	public void ZoomMembers_AfterTheSessionIsDisposed_ChangeNothingAndRaiseNothing()
	{
		TextEditor editor = CreateEditor(14.0);
		int raised = 0;

		var zoom = new WheelZoomSession(editor);

		zoom.FontSizeChanged += (_, _) => raised++;
		zoom.Dispose();

		Assert.IsFalse(zoom.ZoomBy(Notch));
		Assert.IsFalse(zoom.ZoomIn());
		Assert.IsFalse(zoom.ZoomOut());
		Assert.AreEqual(14.0, editor.FontSize);
		Assert.AreEqual(0, raised);
	}

	[TestMethod]
	public void Dispose_CalledTwice_IsHarmless()
	{
		TextEditor editor = CreateEditor(14.0);
		var zoom = new WheelZoomSession(editor);

		zoom.Dispose();
		zoom.Dispose();

		Assert.AreEqual(14.0, editor.FontSize);
	}

	[TestMethod]
	public void NullEditor_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new WheelZoomSession(null!));
}
