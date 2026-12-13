#if AVALONIA
using Avalonia.Controls;
using Avalonia.Styling;

namespace Nickelony.Toolkit.Modal.Avalonia.Tests;

#else
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;

namespace Nickelony.Toolkit.Modal.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies what the window of a modal takes from the options of the call, from one source: where it opens, its taskbar button
/// and its stacking, and how a host restyles it, which a WPF window looks up as a resource and an Avalonia window takes as a class.
/// </summary>
[STATestClass]
public sealed class ModalWindowSettingsTests
{
	[TestMethod]
	public void TheWindowStyleHook_IsStable() =>
#if AVALONIA
		Assert.AreEqual("nickelony-modal-window", ModalResourceKeys.ModalWindowStyleClass);
#else
		Assert.AreEqual("ModalWindowStyle", (string)ModalResourceKeys.ModalWindowStyle.ResourceId);
#endif // AVALONIA

	[TestMethod]
	public void TheWindowStyleKey_StylesTheWindow()
	{
#if AVALONIA
		ModalWindow window = Open(ModalOptions.Default, prepare: null);

		try
		{
			Assert.IsTrue(window.Classes.Contains(ModalResourceKeys.ModalWindowStyleClass));
		}
		finally
		{
			window.Close();
		}
#else
		Style style = new(typeof(Window));

		ModalWindow window = Open(ModalOptions.Default, prepare: created => created.Resources[ModalResourceKeys.ModalWindowStyle] = style);

		try
		{
			Assert.AreSame(style, window.Style);
		}
		finally
		{
			window.Close();
		}
#endif // AVALONIA
	}

	[TestMethod]
	public void TheWindowStyleOption_AppliesTheHostStyleOnTopOfTheModalWindowStyle()
	{
#if AVALONIA
		ModalWindow window = Open(ModalOptions.Default with { WindowStyleClasses = "custom wide" }, prepare: null);

		try
		{
			Assert.IsTrue(window.Classes.Contains(ModalResourceKeys.ModalWindowStyleClass));
			Assert.IsTrue(window.Classes.Contains("custom"));
			Assert.IsTrue(window.Classes.Contains("wide"));
		}
		finally
		{
			window.Close();
		}
#else
		Style themed = new(typeof(Window));
		Style overridden = new(typeof(Window));

		ModalWindow window = Open(
			ModalOptions.Default with
			{
				WindowStyleKey = "custom",
			},

			prepare: created =>
			{
				created.Resources[ModalResourceKeys.ModalWindowStyle] = themed;
				created.Resources["custom"] = overridden;
			}
		);

		try
		{
			Assert.AreSame(overridden, window.Style);
			Assert.AreNotSame(themed, window.Style);
		}
		finally
		{
			window.Close();
		}
#endif // AVALONIA
	}

	[TestMethod]
	public void WindowStartupLocation_CenterOwner_WithoutAnOwner_CentersOnTheScreen()
	{
		ModalWindow window = Open(ModalOptions.Default, prepare: null);

		try
		{
			Assert.AreEqual(WindowStartupLocation.CenterScreen, window.WindowStartupLocation);
		}
		finally
		{
			window.Close();
		}
	}

	[TestMethod]
	public void TheOptions_SetTheTaskbarButton_TheStackingAndTheStartupLocation()
	{
		ModalWindow window = Open(
			ModalOptions.Default with
			{
				ShowInTaskbar = true,
				Topmost = true,
				WindowStartupLocation = WindowStartupLocation.Manual,
			},

			prepare: null
		);

		try
		{
			Assert.IsTrue(window.ShowInTaskbar);
			Assert.IsTrue(window.Topmost);
			Assert.AreEqual(WindowStartupLocation.Manual, window.WindowStartupLocation);
		}
		finally
		{
			window.Close();
		}
	}

	[TestMethod]
	public void TheShowActivatedOption_IsOnByDefault_AndSetsTheWindow()
	{
		Assert.IsTrue(ModalOptions.Default.ShowActivated);

		ModalWindow activated = Open(ModalOptions.Default, prepare: null);
		ModalWindow inactive = Open(ModalOptions.Default with { ShowActivated = false }, prepare: null);

		try
		{
			Assert.IsTrue(activated.ShowActivated);
			Assert.IsFalse(inactive.ShowActivated);
		}
		finally
		{
			activated.Close();
			inactive.Close();
		}
	}

	[TestMethod]
	public void TheWindow_CannotBeResized_UntilTheOptionsSayItCan()
	{
		ModalWindow fixedSize = Open(ModalOptions.Default, prepare: null);
		ModalWindow resizable = Open(
			ModalOptions.Default with
			{
				CanResize = true,
				MinWidth = 210.0,
				MinHeight = 120.0,
			},

			prepare: null
		);

		try
		{
#if AVALONIA
			Assert.IsFalse(fixedSize.CanResize);
			Assert.IsTrue(resizable.CanResize);
#else
			Assert.AreEqual(ResizeMode.NoResize, fixedSize.ResizeMode);
			Assert.AreEqual(ResizeMode.CanResize, resizable.ResizeMode);
#endif // AVALONIA

			Assert.AreEqual(0.0, fixedSize.MinWidth);
			Assert.AreEqual(210.0, resizable.MinWidth);
			Assert.AreEqual(120.0, resizable.MinHeight);
		}
		finally
		{
			fixedSize.Close();
			resizable.Close();
		}
	}

	[TestMethod]
	public void TheTitle_IsTheCaption_AndAMissingCaptionLeavesItEmpty()
	{
		ModalWindow captioned = Open(ModalOptions.Default, prepare: null, caption: "Confirm");
		ModalWindow plain = Open(ModalOptions.Default, prepare: null, caption: null);

		try
		{
			Assert.AreEqual("Confirm", captioned.Title);
			Assert.AreEqual(string.Empty, plain.Title);
		}
		finally
		{
			captioned.Close();
			plain.Close();
		}
	}

	// Creates a window of a modal without a session and shows it without blocking, which lets a test prepare the window first; an
	// environment without a window station is inconclusive.
	private static ModalWindow Open(ModalOptions options, Action<ModalWindow>? prepare, string? caption = "Confirm")
	{
		var window = new ModalWindow(new Border(), caption, options with { IsModal = false });

		prepare?.Invoke(window);

#if AVALONIA
		window.ShowWindow(owner: null, blocks: false, reportFault: static _ => { });
#else
		try
		{
			window.ShowWindow(owner: null, blocks: false, reportFault: static _ => { });
		}
		catch (Win32Exception exception)
		{
			// A session without an interactive window station cannot show any window, which is the environment and not the code.
			Assert.Inconclusive($"The WPF window test requires an interactive window station: {exception.Message}");
			throw;
		}
#endif // AVALONIA

		return window;
	}
}
