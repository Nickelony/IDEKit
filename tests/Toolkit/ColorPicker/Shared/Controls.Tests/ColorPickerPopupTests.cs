using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using Avalonia;
using Avalonia.Controls;
using Element = Avalonia.Controls.Control;
using TestHost = Nickelony.Testing.AvaloniaToolkitTestHost;

namespace Nickelony.Toolkit.ColorPicker.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Controls;
using Element = System.Windows.FrameworkElement;
using TestHost = Nickelony.Testing.WpfToolkitTestHost;

namespace Nickelony.Toolkit.ColorPicker.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies the popup of a picker: it opens below its target or below a rectangle that the host names,
/// a click outside or a close commits, Escape and the cancel restore, and the swatch button opens it and takes
/// the committed color.
/// </summary>
[STATestClass]
[TestCategory(TestCategories.InteractiveWindow)]
public sealed class ColorPickerPopupTests
{
	private static readonly ArgbColor s_orange = ArgbColor.FromRgb(255, 136, 0);

	[TestMethod]
	public void Open_ShowsThePickerBelowTheWholeTarget()
	{
		var target = new Border { Width = 100, Height = 40 };

		using HostWindow window = TestHost.ShowInHostWindow(target);
		using var popup = new ColorPickerPopup(target);

		popup.Open();

		Assert.IsTrue(popup.IsOpen);
		Assert.IsNull(ColorPickerTestHelpers.AnchorOf(popup.Popup));
		Assert.AreSame(popup.Picker, popup.Popup.Child);
	}

	[TestMethod]
	public void Open_AnchorsThePopupToTheRectangleThatTheHostNames()
	{
		var target = new Border { Width = 100, Height = 40 };

		using HostWindow window = TestHost.ShowInHostWindow(target);
		using var popup = new ColorPickerPopup(target);

		popup.Open(new Rect(x: 10, y: 5, width: 16, height: 12));

		Assert.IsTrue(popup.IsOpen);
		Assert.AreEqual(new Rect(x: 10, y: 5, width: 16, height: 12), ColorPickerTestHelpers.AnchorOf(popup.Popup));

		popup.Close();
		popup.Open();

		Assert.IsNull(ColorPickerTestHelpers.AnchorOf(popup.Popup), "The next open starts from the whole target again.");
	}

	[TestMethod]
	public void Open_DoesNothingWhileThePopupIsOpen()
	{
		var target = new Border { Width = 100, Height = 40 };

		using HostWindow window = TestHost.ShowInHostWindow(target);
		using var popup = new ColorPickerPopup(target);

		popup.Open(new Rect(x: 1, y: 2, width: 3, height: 4));
		popup.Open(new Rect(x: 5, y: 6, width: 7, height: 8));

		Assert.AreEqual(new Rect(x: 1, y: 2, width: 3, height: 4), ColorPickerTestHelpers.AnchorOf(popup.Popup));
	}

	[TestMethod]
	public void Close_CommitsTheLiveColor_AsAClickOutsideDoes()
	{
		var target = new Border { Width = 100, Height = 40 };

		using HostWindow window = TestHost.ShowInHostWindow(target);
		using var popup = new ColorPickerPopup(target);

		int commits = 0;
		int closed = 0;

		popup.Picker.ColorCommitted += (_, _) => commits++;
		popup.Closed += (_, _) => closed++;

		popup.Open();
		popup.Picker.SetLiveFromArgb(s_orange);
		popup.Close();
		ColorPickerTestHelpers.Pump(target);

		Assert.IsFalse(popup.IsOpen);
		Assert.AreEqual(s_orange, popup.Picker.Color);
		Assert.AreEqual(1, commits);
		Assert.AreEqual(1, closed);
	}

	[TestMethod]
	public void ADismissedPopup_CommitsToo()
	{
		var target = new Border { Width = 100, Height = 40 };

		using HostWindow window = TestHost.ShowInHostWindow(target);
		using var popup = new ColorPickerPopup(target);

		int commits = 0;

		popup.Picker.ColorCommitted += (_, _) => commits++;

		popup.Open();
		popup.Picker.SetLiveFromArgb(s_orange);
		popup.Popup.IsOpen = false;
		ColorPickerTestHelpers.Pump(target);

		Assert.AreEqual(s_orange, popup.Picker.Color);
		Assert.AreEqual(1, commits);
	}

	[TestMethod]
	public void ADismissedPopup_IgnoresAnOpenForTheClickThatDismissedIt_AndOpensAgainAfterTheGuard()
	{
		var target = new Border { Width = 100, Height = 40 };
		var clock = new FakeTimeProvider();

		using HostWindow window = TestHost.ShowInHostWindow(target);
		using var popup = new ColorPickerPopup(target) { TimeProvider = clock };

		popup.Open();
		popup.Popup.IsOpen = false;
		ColorPickerTestHelpers.Pump(target);

		popup.Open();

		Assert.IsFalse(popup.IsOpen, "The click that dismissed the popup must not open it again.");

		clock.Advance(TimeSpan.FromMilliseconds(249));
		popup.Open();

		Assert.IsFalse(popup.IsOpen);

		clock.Advance(TimeSpan.FromMilliseconds(1));
		popup.Open();

		Assert.IsTrue(popup.IsOpen);
	}

	[TestMethod]
	public void ACloseOrAnAnswer_DoesNotGuardTheNextOpen()
	{
		var target = new Border { Width = 100, Height = 40 };

		using HostWindow window = TestHost.ShowInHostWindow(target);
		using var popup = new ColorPickerPopup(target) { TimeProvider = new FakeTimeProvider() };

		popup.Open();
		popup.Close();
		ColorPickerTestHelpers.Pump(target);
		popup.Open();

		Assert.IsTrue(popup.IsOpen);

		popup.Picker.Cancel();
		ColorPickerTestHelpers.Pump(target);
		popup.Open();

		Assert.IsTrue(popup.IsOpen);
	}

	[TestMethod]
	public void ACancel_ClosesThePopupAndRestoresTheOpeningColor_WithNoCommit()
	{
		var target = new Border { Width = 100, Height = 40 };

		using HostWindow window = TestHost.ShowInHostWindow(target);
		using var popup = new ColorPickerPopup(target, new ColorPicker { Color = ArgbColor.FromRgb(0, 0, 255) });

		int commits = 0;
		int cancels = 0;

		popup.Picker.ColorCommitted += (_, _) => commits++;
		popup.Picker.ColorCanceled += (_, _) => cancels++;

		popup.Open();
		popup.Picker.SetLiveFromArgb(s_orange);
		popup.Picker.Cancel();

		Assert.IsFalse(popup.IsOpen);
		Assert.AreEqual(ArgbColor.FromRgb(0, 0, 255), popup.Picker.Color);
		Assert.AreEqual(ArgbColor.FromRgb(0, 0, 255), popup.Picker.LiveColor);
		Assert.AreEqual(0, commits);
		Assert.AreEqual(1, cancels);
	}

	[TestMethod]
	public void ACommitOfThePicker_ClosesThePopupOnce()
	{
		var target = new Border { Width = 100, Height = 40 };

		using HostWindow window = TestHost.ShowInHostWindow(target);
		using var popup = new ColorPickerPopup(target);

		int commits = 0;
		int closed = 0;

		popup.Picker.ColorCommitted += (_, _) => commits++;
		popup.Closed += (_, _) => closed++;

		popup.Open();
		popup.Picker.Commit();
		ColorPickerTestHelpers.Pump(target);

		Assert.IsFalse(popup.IsOpen);
		Assert.AreEqual(1, commits, "The close that the commit causes does not commit again.");
		Assert.AreEqual(1, closed);
	}

	[TestMethod]
	public void ThePopup_OpensAgainAfterItClosed()
	{
		var target = new Border { Width = 100, Height = 40 };

		using HostWindow window = TestHost.ShowInHostWindow(target);
		using var popup = new ColorPickerPopup(target);

		int commits = 0;

		popup.Picker.ColorCommitted += (_, _) => commits++;

		popup.Open();
		popup.Close();
		popup.Open();

		Assert.IsTrue(popup.IsOpen);

		popup.Close();

		Assert.AreEqual(2, commits);
	}

	[TestMethod]
	public void Close_DoesNothingWhileThePopupIsClosed()
	{
		var target = new Border { Width = 100, Height = 40 };

		using HostWindow window = TestHost.ShowInHostWindow(target);
		using var popup = new ColorPickerPopup(target);

		int commits = 0;

		popup.Picker.ColorCommitted += (_, _) => commits++;

		popup.Close();

		Assert.AreEqual(0, commits);
	}

	[TestMethod]
	public void Dispose_ClosesAnOpenPopup_AndOpenIsRefusedAfterIt()
	{
		var target = new Border { Width = 100, Height = 40 };

		using HostWindow window = TestHost.ShowInHostWindow(target);
		var popup = new ColorPickerPopup(target);

		popup.Open();

		popup.Dispose();
		popup.Dispose();

		Assert.IsFalse(popup.IsOpen);
		Assert.ThrowsExactly<ObjectDisposedException>(() => popup.Open());
	}

	[TestMethod]
	public void Dispose_OfAnOpenPopup_EndsTheEditAsACancel_RaisingTheEventsOnce()
	{
		var target = new Border { Width = 100, Height = 40 };

		using HostWindow window = TestHost.ShowInHostWindow(target);

		var picker = new ColorPicker { Color = ArgbColor.FromRgb(0, 0, 255) };
		var popup = new ColorPickerPopup(target, picker);

		int commits = 0;
		int cancels = 0;
		int closes = 0;

		picker.ColorCommitted += (_, _) => commits++;
		picker.ColorCanceled += (_, _) => cancels++;
		popup.Closed += (_, _) => closes++;

		popup.Open();
		picker.SetLiveFromArgb(s_orange);

		Assert.IsTrue(picker.IsInPopup);

		popup.Dispose();
		ColorPickerTestHelpers.Pump(target);

		Assert.IsFalse(popup.IsOpen);
		Assert.IsFalse(picker.IsInPopup, "The picker leaves the popup mode.");
		Assert.AreEqual(ArgbColor.FromRgb(0, 0, 255), picker.Color);
		Assert.AreEqual(ArgbColor.FromRgb(0, 0, 255), picker.LiveColor, "The edit that nobody accepted is dropped.");
		Assert.AreEqual(0, commits);
		Assert.AreEqual(1, cancels);
		Assert.AreEqual(1, closes);
	}

	[TestMethod]
	public void Dispose_OfAClosedPopup_RaisesNothing()
	{
		var target = new Border { Width = 100, Height = 40 };

		using HostWindow window = TestHost.ShowInHostWindow(target);

		var picker = new ColorPicker();
		var popup = new ColorPickerPopup(target, picker);

		int events = 0;

		picker.ColorCommitted += (_, _) => events++;
		picker.ColorCanceled += (_, _) => events++;
		popup.Closed += (_, _) => events++;

		popup.Dispose();

		Assert.AreEqual(0, events);
	}

	[TestMethod]
	public void Dispose_LetsGoOfThePicker_SoANewPopupCanShowIt()
	{
		var target = new Border { Width = 100, Height = 40 };

		using HostWindow window = TestHost.ShowInHostWindow(target);

		var picker = new ColorPicker();
		var first = new ColorPickerPopup(target, picker);

		first.Open();
		first.Dispose();

		Assert.IsNull(first.Popup.Child);

		using var second = new ColorPickerPopup(target, picker);

		second.Open();

		Assert.IsTrue(second.IsOpen);
		Assert.AreSame(picker, second.Popup.Child);
	}

	[TestMethod]
	public void TheConstructor_RefusesANullTarget() => Assert.ThrowsExactly<ArgumentNullException>(() => new ColorPickerPopup(null!));

	[TestMethod]
	public void ThePickerOfTheButton_ShowsInThePopupThatTheButtonOpens_AndACommitSetsTheColorOfTheButton()
	{
		var button = new ColorPickerButton { Color = ArgbColor.FromRgb(0, 0, 255) };

		using HostWindow window = TestHost.ShowInHostWindow(button);

		button.OpenPicker();

		Assert.IsTrue(button.IsPickerOpen);
		Assert.AreEqual(ArgbColor.FromRgb(0, 0, 255), button.Picker.Color);

		button.Picker.SetLiveFromArgb(s_orange);
		button.Picker.Commit();

		Assert.IsFalse(button.IsPickerOpen);
		Assert.AreEqual(s_orange, button.Color);
	}

	[TestMethod]
	public void ACancelInThePopupOfTheButton_LeavesTheColorOfTheButton()
	{
		var button = new ColorPickerButton { Color = ArgbColor.FromRgb(0, 0, 255) };

		using HostWindow window = TestHost.ShowInHostWindow(button);

		button.OpenPicker();
		button.Picker.SetLiveFromArgb(s_orange);
		button.Picker.Cancel();

		Assert.AreEqual(ArgbColor.FromRgb(0, 0, 255), button.Color);
	}

	[TestMethod]
	public void TheButton_DoesNotOpenAgainForTheClickThatDismissedIt()
	{
		// The clock of the popup stands still, so a slow pump cannot let the guard run out.
		var button = new ColorPickerButton { TimeProvider = new FakeTimeProvider() };

		using HostWindow window = TestHost.ShowInHostWindow(button);

		button.OpenPicker();
		button.PickerPopup!.Popup.IsOpen = false;
		ColorPickerTestHelpers.Pump(button);
		button.OpenPicker();

		Assert.IsFalse(
			button.IsPickerOpen,
			"The click that dismissed the popup reaches the button a moment later, and it must not open the popup again."
		);
	}

	[TestMethod]
	public void TheButton_OpensAgainAfterACommitOfThePicker()
	{
		var button = new ColorPickerButton();

		using HostWindow window = TestHost.ShowInHostWindow(button);

		button.OpenPicker();
		button.Picker.Commit();
		ColorPickerTestHelpers.Pump(button);
		button.OpenPicker();

		Assert.IsTrue(button.IsPickerOpen);

		button.Picker.Cancel();
	}
}
