#if AVALONIAMESSAGEBOX
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using IconImage = Avalonia.Media.IImage;

namespace Nickelony.Toolkit.MessageBox.Avalonia.Tests;

#else
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using IconImage = System.Windows.Media.ImageSource;

namespace Nickelony.Toolkit.MessageBox.Wpf.Tests;

#endif // AVALONIAMESSAGEBOX

/// <summary>Opens, clicks and awaits the message box windows of the shared tests, one body for both toolkits.</summary>
internal static class MessageBoxWindowTestHelpers
{
	/// <summary>Returns the options without the sound of the icon, so a test run stays quiet; the Avalonia window plays none.</summary>
	internal static MessageBoxWindowOptions Quiet(MessageBoxWindowOptions options)
	{
#if AVALONIAMESSAGEBOX
		return options;
#else
		return options with { PlaysSound = false };
#endif // AVALONIAMESSAGEBOX
	}

	/// <summary>Creates a quiet window with a text message and presents it as a window that does not block.</summary>
	/// <remarks>The caller closes the window. <paramref name="prepare"/> runs between the creation and the presentation, where a test adds a resource.</remarks>
	internal static MessageBoxWindow Open(
		MessageBoxWindowOptions options,
		MessageBoxButtons buttons,
		out Task<MessageBoxOutcome> outcome,
		MessageBoxDefaultButton defaultButton = MessageBoxDefaultButton.None,
		MessageBoxIcon icon = MessageBoxIcon.Question,
		object? message = null,
		Action<MessageBoxWindow>? prepare = null,
		Window? owner = null
	)
	{
		options = Quiet(options);

		MessageBoxWindow window = MessageBoxWindow.Create(message: message ?? "Save the changes?", caption: "Unsaved changes", icon, options);

		prepare?.Invoke(window);

		outcome = PresentAsync(
			window,
			MessageBoxButtonFactory.Create(buttons, defaultButton, labels: options.Labels, defaultButtonStyleKey: options.DefaultButtonStyleKey),
			owner
		);

		return window;
	}

	/// <summary>Creates a quiet window with the buttons of a preset set and presents it as a window that does not block.</summary>
	internal static MessageBoxWindow Open(
		MessageBoxWindowOptions options,
		MessageBoxButtons buttons = MessageBoxButtons.YesNoCancel,
		MessageBoxIcon icon = MessageBoxIcon.Question,
		Action<MessageBoxWindow>? prepare = null,
		Window? owner = null
	)
	{
		return Open(options, buttons, outcome: out _, defaultButton: MessageBoxDefaultButton.Button1, icon, message: null, prepare, owner);
	}

	/// <summary>Presents the window as a window that does not block, and reports an environment without a window station as inconclusive.</summary>
	internal static Task<TOutcome> PresentAsync<TOutcome>(
		MessageBoxWindow window,
		IReadOnlyList<MessageBoxButton<TOutcome>> buttons,
		Window? owner = null
	)
		where TOutcome : struct
	{
#if AVALONIAMESSAGEBOX
		return window.PresentAsync(owner, buttons, isModal: false);
#else
		try
		{
			return window.PresentAsync(owner, buttons, isModal: false);
		}
		catch (Win32Exception exception)
		{
			// A session without an interactive window station cannot show any window, which is the environment and not the code.
			Assert.Inconclusive($"The WPF window test requires an interactive window station: {exception.Message}");
			throw;
		}
#endif // AVALONIAMESSAGEBOX
	}

	/// <summary>Raises the click of a button the way a press would.</summary>
	internal static void Click(Button button)
	{
#if AVALONIAMESSAGEBOX
		button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
#else
		button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
#endif // AVALONIAMESSAGEBOX
	}

	/// <summary>Waits for the task of a window that closed, with the dispatcher pumped where the toolkit needs it.</summary>
	internal static T Await<T>(Task<T> task)
	{
#if AVALONIAMESSAGEBOX
		Dispatcher.UIThread.RunJobs();
#endif // AVALONIAMESSAGEBOX
		Assert.IsTrue(task.Wait(TimeSpan.FromSeconds(5.0)), "The window did not answer.");

		return task.Result;
	}

	/// <summary>Returns the text of a preset button.</summary>
	internal static string CaptionOf(Button button) => (string)button.Content!;

	/// <summary>
	/// Shows a box through the <c>ShowAsync</c> call a host makes, reads a value from the open window and closes it, and returns the value and
	/// the outcome of the box.
	/// </summary>
	/// <remarks>
	/// A WPF box is modal, so the read runs on the dispatcher inside the call of <paramref name="show"/>. An Avalonia box returns at once, so the
	/// read runs after the call. Either way the owner holds the box in its owned windows.
	/// </remarks>
	internal static (T Value, TOutcome Outcome) ShowAndRead<T, TOutcome>(Func<Window, Task<TOutcome>> show, Func<MessageBoxWindow, T> read)
		where TOutcome : struct
	{
		var owner = new Window();

		try
		{
			owner.Show();

			T value = default!;

			MessageBoxWindow Find() => owner.OwnedWindows.OfType<MessageBoxWindow>().Single();

#if AVALONIAMESSAGEBOX
			Task<TOutcome> task = show(owner);
			MessageBoxWindow box = Find();

			value = read(box);
			box.Close();
#else
			owner.Dispatcher.BeginInvoke(
				System.Windows.Threading.DispatcherPriority.Background,

				() =>
				{
					MessageBoxWindow box = Find();

					value = read(box);
					box.Close();
				}
			);

			Task<TOutcome> task = show(owner);
#endif // AVALONIAMESSAGEBOX

			return (value, Await(task));
		}
		finally
		{
			owner.Close();
		}
	}

	/// <summary>Creates a one-pixel image, a new one on every call.</summary>
	internal static IconImage CreateImage()
	{
#if AVALONIAMESSAGEBOX
		return new WriteableBitmap(size: new PixelSize(1, 1), dpi: new Vector(96.0, 96.0), format: PixelFormat.Bgra8888, alphaFormat: AlphaFormat.Premul);
#else
		BitmapSource image = BitmapSource.Create(pixelWidth: 1, pixelHeight: 1, dpiX: 96.0, dpiY: 96.0, pixelFormat: PixelFormats.Bgra32, palette: null, pixels: new byte[4], stride: 4);

		image.Freeze();

		return image;
#endif // AVALONIAMESSAGEBOX
	}

	/// <summary>Creates a style for the window, a new one on every call.</summary>
	internal static Style CreateWindowStyle()
	{
#if AVALONIAMESSAGEBOX
		return new Style(selector => selector.OfType<Window>());
#else
		return new Style(typeof(Window));
#endif // AVALONIAMESSAGEBOX
	}

	/// <summary>Creates a style for a button, a new one on every call.</summary>
	internal static Style CreateButtonStyle()
	{
#if AVALONIAMESSAGEBOX
		return new Style(selector => selector.OfType<Button>());
#else
		return new Style(typeof(Button));
#endif // AVALONIAMESSAGEBOX
	}
}
