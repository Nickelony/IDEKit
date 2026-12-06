#if AVALONIA
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Element = Avalonia.Controls.Control;
using IconImage = Avalonia.Media.IImage;

namespace Nickelony.Toolkit.MessageBox.Avalonia.Tests;

#else
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Element = System.Windows.FrameworkElement;
using IconImage = System.Windows.Media.ImageSource;

namespace Nickelony.Toolkit.MessageBox.Wpf.Tests;

#endif // AVALONIA

/// <summary>Opens, clicks and awaits the message boxes of the shared tests, one body for both toolkits.</summary>
internal static class MessageBoxPresenterTestHelpers
{
	/// <summary>
	/// Returns the options without the sound of the icon, so a test run stays quiet; the Avalonia window plays none.
	/// </summary>
	internal static MessageBoxPresentationOptions Quiet(MessageBoxPresentationOptions options)
	{
#if AVALONIA
		return options;
#else
		return options with { PlaySound = false };
#endif // AVALONIA
	}

	/// <summary>
	/// Returns the options with a window that does not block, so a test shows a box without waiting for it and the call returns
	/// at once; the overlay never blocks.
	/// </summary>
	internal static MessageBoxPresentationOptions NonBlocking(MessageBoxPresentationOptions options) =>
		options with
		{
			Modal = options.Modal with { IsModal = false },
		};

	/// <summary>
	/// Shows a quiet box with a text message and the buttons of a preset set as a window that does not block, and returns what
	/// a test reads and closes.
	/// </summary>
	/// <remarks>The caller closes the box.</remarks>
	internal static MessageBoxTestHost Open(
		MessageBoxPresentationOptions options,
		MessageBoxButtons buttons,
		out Task<MessageBoxOutcome> outcome,
		MessageBoxDefaultButton defaultButton = MessageBoxDefaultButton.None,
		MessageBoxIcon icon = MessageBoxIcon.Question,
		object? message = null,
		Window? owner = null
	)
	{
		return Open(
			options,
			MessageBoxButtonFactory.Create(buttons, defaultButton, labels: options.Labels),
			out outcome,
			caption: "Unsaved changes",
			icon,
			message,
			owner
		);
	}

	/// <summary>Shows a quiet box with the buttons of a preset set as a window that does not block.</summary>
	internal static MessageBoxTestHost Open(
		MessageBoxPresentationOptions options,
		MessageBoxButtons buttons = MessageBoxButtons.YesNoCancel,
		MessageBoxIcon icon = MessageBoxIcon.Question,
		Window? owner = null
	)
	{
		return Open(options, buttons, outcome: out _, defaultButton: MessageBoxDefaultButton.Button1, icon, message: null, owner);
	}

	/// <summary>Shows a quiet box with the host's own buttons as a window that does not block.</summary>
	internal static MessageBoxTestHost Open<TOutcome>(
		MessageBoxPresentationOptions options,
		IReadOnlyList<MessageBoxButton<TOutcome>> buttons,
		out Task<TOutcome> outcome,
		string? caption = "Unsaved changes",
		MessageBoxIcon icon = MessageBoxIcon.Question,
		object? message = null,
		Window? owner = null,
		CancellationToken cancellationToken = default
	)
		where TOutcome : struct
	{
		outcome = PresentAsync(
			owner,
			options,
			buttons,
			out MessageBoxContent content,
			caption,
			icon,
			message: message ?? "Save the changes?",
			cancellationToken: cancellationToken
		);

		return new MessageBoxTestHost(content);
	}

	/// <summary>
	/// Shows a box through the presenter as the call of a host does, without blocking, and returns the task
	/// of its answer.
	/// </summary>
	/// <param name="content">The content that the box shows, which a test reads and clicks.</param>
	internal static Task<TOutcome> PresentAsync<TOutcome>(
		Window? owner,
		MessageBoxPresentationOptions options,
		IReadOnlyList<MessageBoxButton<TOutcome>> buttons,
		out MessageBoxContent content,
		string? caption = "Unsaved changes",
		MessageBoxIcon icon = MessageBoxIcon.Question,
		MessageBoxInput? input = null,
		object? message = null,
		CancellationToken cancellationToken = default
	)
		where TOutcome : struct
	{
#if AVALONIA
		return MessageBoxPresenter.PresentAsync(
			owner,
			message: message ?? "Save the changes?",
			caption,
			icon,
			buttons,
			options: NonBlocking(Quiet(options)),
			input,
			blocks: false,
			cancellationToken,
			out content
		);
#else
		try
		{
			return MessageBoxPresenter.PresentAsync(
				owner,
				message: message ?? "Save the changes?",
				caption,
				icon,
				buttons,
				options: NonBlocking(Quiet(options)),
				input,
				blocks: false,
				cancellationToken,
				out content
			);
		}
		catch (Win32Exception exception)
		{
			// A session without an interactive window station cannot show any window, which is the environment and not the code.
			Assert.Inconclusive($"The WPF window test requires an interactive window station: {exception.Message}");
			throw;
		}
#endif // AVALONIA
	}

	/// <summary>
	/// Shows a text prompt through the presenter as the call of a host does, without blocking, and returns the task
	/// of its answer.
	/// </summary>
	/// <param name="content">The content that the box shows, which a test reads and clicks.</param>
	internal static Task<MessageBoxPromptResult> PresentPromptAsync(
		Window? owner,
		MessageBoxPresentationOptions options,
		MessageBoxPromptOptions prompt,
		out MessageBoxContent content,
		CancellationToken cancellationToken = default
	)
	{
#if AVALONIA
		return MessageBoxPresenter.PresentPromptAsync(
			owner,
			message: "Name of the new file:",
			caption: "New file",
			icon: MessageBoxIcon.None,
			prompt,
			options: NonBlocking(Quiet(options)),
			blocks: false,
			cancellationToken,
			out content
		);
#else
		try
		{
			return MessageBoxPresenter.PresentPromptAsync(
				owner,
				message: "Name of the new file:",
				caption: "New file",
				icon: MessageBoxIcon.None,
				prompt,
				options: NonBlocking(Quiet(options)),
				blocks: false,
				cancellationToken,
				out content
			);
		}
		catch (Win32Exception exception)
		{
			// A session without an interactive window station cannot show any window, which is the environment and not the code.
			Assert.Inconclusive($"The WPF window test requires an interactive window station: {exception.Message}");
			throw;
		}
#endif // AVALONIA
	}

	/// <summary>
	/// Returns the element that has the focus in the window, which is the logical focus in WPF because a test window
	/// is not always active.
	/// </summary>
	internal static object? FocusedElementOf(Window window)
	{
#if AVALONIA
		return window.FocusManager?.GetFocusedElement();
#else
		return FocusManager.GetFocusedElement(window);
#endif // AVALONIA
	}

	/// <summary>
	/// Sets the text of a text box and lets the box that watches the text hear the change, which Avalonia raises
	/// after the call.
	/// </summary>
	internal static void SetText(TextBox box, string text)
	{
		box.Text = text;

#if AVALONIA
		Dispatcher.UIThread.RunJobs();
#endif // AVALONIA
	}

	/// <summary>
	/// Finds the first descendant of a type below an element of the box, which a test reads without knowing
	/// its template.
	/// </summary>
	internal static T? Descendant<T>(Element root)
		where T : Element
	{
#if AVALONIA
		return root.GetVisualDescendants().OfType<T>().FirstOrDefault();
#else
		return Nickelony.Testing.WpfToolkitTestHost.FindVisualDescendants<T>(root).FirstOrDefault();
#endif // AVALONIA
	}

	/// <summary>
	/// Shows an owner window that an overlay box can show in; an environment without a window station is inconclusive.
	/// </summary>
	internal static Window ShowOwner()
	{
		var owner = new Window { Width = 400, Height = 300 };

#if AVALONIA
		owner.Show();
		Dispatcher.UIThread.RunJobs();
#else
		try
		{
			owner.Show();
			owner.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() => { }));
		}
		catch (Win32Exception exception)
		{
			Assert.Inconclusive($"The WPF window test requires an interactive window station: {exception.Message}");
			throw;
		}
#endif // AVALONIA

		return owner;
	}

	/// <summary>Finds the overlay that holds the content, once the layer has laid it out.</summary>
	internal static ModalOverlay? OverlayOf(MessageBoxContent content)
	{
#if AVALONIA
		return content.FindAncestorOfType<ModalOverlay>();
#else
		DependencyObject? current = content;

		while (current is not null and not ModalOverlay)
			current = VisualTreeHelper.GetParent(current);

		return current as ModalOverlay;
#endif // AVALONIA
	}

	/// <summary>Returns the overlays that the owner window holds.</summary>
	internal static IReadOnlyList<ModalOverlay> OverlaysIn(Window owner)
	{
#if AVALONIA
		return [.. OverlayLayer.GetOverlayLayer(owner)!.Children.OfType<ModalOverlay>()];
#else
		AdornerDecorator decorator = Nickelony.Testing.WpfToolkitTestHost.FindVisualDescendants<AdornerDecorator>(owner).First();
		Adorner[] adorners = decorator.AdornerLayer.GetAdorners(decorator.Child) ?? [];

		// The adorner is internal to the modal package, so the overlay is found as the visual child of any adorner that holds one.
		return [.. adorners.Select(adorner => VisualTreeHelper.GetChild(adorner, 0)).OfType<ModalOverlay>()];
#endif // AVALONIA
	}

	/// <summary>
	/// Returns the window that holds the content, or <see langword="null"/> when the content is not in a window
	/// of its own.
	/// </summary>
	internal static Window? WindowOf(MessageBoxContent content)
	{
		// The window of a modal holds the content as its own content, whereas an owner window holds the content of the host.
#if AVALONIA
		return TopLevel.GetTopLevel(content) is Window window && ReferenceEquals(window.Content, content) ? window : null;
#else
		return Window.GetWindow(content) is { } window && ReferenceEquals(window.Content, content) ? window : null;
#endif // AVALONIA
	}

	/// <summary>
	/// Raises a key press at the element the way the keyboard would, tunneling first and then bubbling,
	/// and reports whether it was handled.
	/// </summary>
	internal static bool RaiseKey(Element element, Key key)
	{
#if AVALONIA
		var args = new KeyEventArgs
		{
			RoutedEvent = InputElement.KeyDownEvent,
			Key = key,
			Source = element,
		};

		element.RaiseEvent(args);

		return args.Handled;
#else
		PresentationSource source = PresentationSource.FromVisual(element)!;

		var preview = new KeyEventArgs(keyboard: Keyboard.PrimaryDevice, inputSource: source, timestamp: 0, key)
		{
			RoutedEvent = Keyboard.PreviewKeyDownEvent,
		};

		element.RaiseEvent(preview);

		if (preview.Handled)
			return true;

		var bubble = new KeyEventArgs(keyboard: Keyboard.PrimaryDevice, inputSource: source, timestamp: 0, key)
		{
			RoutedEvent = Keyboard.KeyDownEvent,
		};

		element.RaiseEvent(bubble);

		return bubble.Handled;
#endif // AVALONIA
	}

	/// <summary>
	/// Presses Escape the way the user does in the presentation of the content: an overlay answers the key itself, and a
	/// window answers it through the button with the cancel role.
	/// </summary>
	internal static void PressEscape(MessageBoxContent content)
	{
		if (OverlayOf(content) is { } overlay)
		{
			_ = RaiseKey(overlay, Key.Escape);
			return;
		}

		if (content.Buttons.FirstOrDefault(button => button.IsCancel) is { } cancel)
			Click(cancel);
	}

	/// <summary>Raises the click of a button the way a press would.</summary>
	internal static void Click(Button button)
	{
#if AVALONIA
		button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
#else
		button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
#endif // AVALONIA
	}

	/// <summary>
	/// Waits for the task of a box that answered, with the dispatcher pumped where the toolkit needs it.
	/// </summary>
	internal static T Await<T>(Task<T> task)
	{
#if AVALONIA
		Dispatcher.UIThread.RunJobs();
#endif // AVALONIA
		Assert.IsTrue(task.Wait(TimeSpan.FromSeconds(5.0)), "The box did not answer.");

		return task.Result;
	}

	/// <summary>
	/// Runs what other threads posted to the UI thread of the test, which a token canceled off that thread does, and returns when
	/// the task completed or the wait ran out.
	/// </summary>
	internal static void PumpUntilCompleted(Task task)
	{
		for (int attempt = 0; attempt < 500 && !task.IsCompleted; attempt++)
		{
#if AVALONIA
			Dispatcher.UIThread.RunJobs();
#else
			System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() => { }));
#endif // AVALONIA
			Thread.Sleep(10);
		}
	}

	/// <summary>Waits for a box that was canceled by its token and returns what its task threw.</summary>
	internal static Exception AwaitCanceled<T>(Task<T> task)
	{
#if AVALONIA
		Dispatcher.UIThread.RunJobs();
#endif // AVALONIA
		AggregateException aggregate = Assert.ThrowsExactly<AggregateException>(() => task.Wait(TimeSpan.FromSeconds(5.0)));

		return aggregate.InnerException ?? aggregate;
	}

	/// <summary>Returns the text of a preset button.</summary>
	internal static string CaptionOf(Button button) => (string)button.Content!;

	/// <summary>
	/// Shows a box through the <c>ShowAsync</c> call a host makes, reads a value from the open window
	/// and closes it, and returns the value and the outcome of the box.
	/// </summary>
	/// <remarks>
	/// A WPF box is modal, so the read runs on the dispatcher inside the call of <paramref name="show"/>.
	/// An Avalonia box returns at once, so the read runs after the call. Either way the owner holds the box
	/// in its owned windows.
	/// </remarks>
	internal static (T Value, TOutcome Outcome) ShowAndRead<T, TOutcome>(Func<Window, Task<TOutcome>> show, Func<MessageBoxTestHost, T> read)
		where TOutcome : struct
	{
		var owner = new Window();

		try
		{
			owner.Show();

			T value = default!;

			MessageBoxTestHost Find() => new(owner.OwnedWindows.Cast<Window>().Single(window => window.Content is MessageBoxContent));

#if AVALONIA
			Task<TOutcome> task = show(owner);
			MessageBoxTestHost box = Find();

			value = read(box);
			box.Close();
#else
			owner.Dispatcher.BeginInvoke(
				System.Windows.Threading.DispatcherPriority.Background,

				() =>
				{
					MessageBoxTestHost box = Find();

					value = read(box);
					box.Close();
				}
			);

			Task<TOutcome> task = show(owner);

			// The dialog opens from the dispatcher, which runs the queued action inside the loop of the dialog.
			owner.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() => { }));
#endif // AVALONIA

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
#if AVALONIA
		return new WriteableBitmap(
			size: new PixelSize(1, 1),
			dpi: new Vector(96.0, 96.0),
			format: PixelFormat.Bgra8888,
			alphaFormat: AlphaFormat.Premul
		);
#else
		var image = BitmapSource.Create(
			pixelWidth: 1,
			pixelHeight: 1,
			dpiX: 96.0,
			dpiY: 96.0,
			pixelFormat: PixelFormats.Bgra32,
			palette: null,
			pixels: new byte[4],
			stride: 4
		);

		image.Freeze();

		return image;
#endif // AVALONIA
	}

	/// <summary>Creates a style for the window, a new one on every call.</summary>
	internal static Style CreateWindowStyle()
	{
#if AVALONIA
		return new Style(selector => selector.OfType<Window>());
#else
		return new Style(typeof(Window));
#endif // AVALONIA
	}

	/// <summary>Creates a style for a button, a new one on every call.</summary>
	internal static Style CreateButtonStyle()
	{
#if AVALONIA
		return new Style(selector => selector.OfType<Button>());
#else
		return new Style(typeof(Button));
#endif // AVALONIA
	}
}

/// <summary>
/// A box that a test opened as a window that does not block: the window that holds its content, the content, and the buttons
/// and the title that the tests read.
/// </summary>
internal sealed class MessageBoxTestHost
{
	/// <summary>Reads the box whose content shows in a window of its own.</summary>
	internal MessageBoxTestHost(MessageBoxContent content)
	{
		Content = content;
		Window = MessageBoxPresenterTestHelpers.WindowOf(content)!;
	}

	/// <summary>Reads the box that a window holds.</summary>
	internal MessageBoxTestHost(Window window)
	{
		Window = window;
		Content = (MessageBoxContent)window.Content!;
	}

	internal Window Window { get; }

	internal MessageBoxContent Content { get; }

	internal IReadOnlyList<Button> Buttons => Content.Buttons;

	internal string? Title => Window.Title;

	/// <summary>Closes the window of the box, which answers as the close button of the window does.</summary>
	internal void Close() => Window.Close();
}
