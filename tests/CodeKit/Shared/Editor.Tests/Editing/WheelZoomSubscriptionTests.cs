using Nickelony.CodeKit.Editor.Zoom;
#if AVALONIAEDIT
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia.Editing;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Input;
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf.Editing;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIAEDIT

[STATestClass]
public sealed class WheelZoomSubscriptionTests
{
	// The delta that one notch of the wheel reports in the engine.
#if AVALONIAEDIT
	private const double Notch = 1.0;
#else
	private const double Notch = 120.0;
#endif // AVALONIAEDIT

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

		using var zoom = new WheelZoomSubscription(editor);

		Assert.IsTrue(zoom.ZoomBy(-Notch));
		Assert.AreEqual(13.0, editor.FontSize);
	}

	[TestMethod]
	public void ZoomBy_AWholeNotchAwayFromTheUser_MakesTheFontOneStepLarger()
	{
		TextEditor editor = CreateEditor(14.0);

		using var zoom = new WheelZoomSubscription(editor);

		Assert.IsTrue(zoom.ZoomBy(Notch));
		Assert.AreEqual(15.0, editor.FontSize);
	}

	[TestMethod]
	public void ZoomBy_SmallTrackpadDeltas_ChangeTheSizeOnlyWhenTheyAddUpToANotch()
	{
		TextEditor editor = CreateEditor(14.0);
		int raised = 0;

		using var zoom = new WheelZoomSubscription(editor);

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

		using var zoom = new WheelZoomSubscription(editor, new WheelZoomOptions { MaxFontSize = 16.0 });

		zoom.FontSizeChanged += (_, _) => raised++;

		Assert.IsFalse(zoom.ZoomBy(Notch));
		Assert.AreEqual(16.0, editor.FontSize);
		Assert.AreEqual(0, raised);
	}

	[TestMethod]
	public void ZoomBy_UsesTheStepOfTheOptions()
	{
		TextEditor editor = CreateEditor(14.0);

		using var zoom = new WheelZoomSubscription(editor, new WheelZoomOptions { FontSizeStep = 2.0 });

		zoom.ZoomBy(2 * Notch);

		Assert.AreEqual(18.0, editor.FontSize);
	}

#if !AVALONIAEDIT
	[TestMethod]
	public void AWheelTurnWithoutCtrl_ChangesNothingAndStaysUnhandled()
	{
		TextEditor editor = CreateEditor(14.0);

		using var zoom = new WheelZoomSubscription(editor);

		var wheel = new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, (int)Notch)
		{
			RoutedEvent = UIElement.PreviewMouseWheelEvent,
			Source = editor,
		};

		editor.RaiseEvent(wheel);

		Assert.AreEqual(14.0, editor.FontSize);
		Assert.IsFalse(wheel.Handled);
	}
#endif // !AVALONIAEDIT

	[TestMethod]
	public void Dispose_CalledTwice_IsHarmless()
	{
		TextEditor editor = CreateEditor(14.0);
		var zoom = new WheelZoomSubscription(editor);

		zoom.Dispose();
		zoom.Dispose();

		Assert.AreEqual(14.0, editor.FontSize);
	}

	[TestMethod]
	public void NullEditor_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new WheelZoomSubscription(null!));
}
