using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Nickelony.Toolkit.Windowing;
using Nickelony.Toolkit.Windowing.Avalonia;

namespace Nickelony.Toolkit.Modal.Avalonia;

/// <summary>The window that shows a modal when the presentation is a window.</summary>
/// <remarks>
/// The window is internal because a host reaches it through <see cref="ModalPresenter"/> and styles it through
/// <see cref="ModalResourceKeys.ModalWindowStyleClass"/>.
/// </remarks>
internal sealed class ModalWindow : Window
{
	private readonly object _content;
	private readonly ModalOptions _options;

	internal ModalWindow(object content, string? caption, ModalOptions options)
	{
		_content = content;
		_options = options;

		Title = caption ?? string.Empty;
		Focusable = true;
		CanResize = options.CanResize;
		MinWidth = options.MinWidth;
		MinHeight = options.MinHeight;
		SizeToContent = SizeToContent.WidthAndHeight;
		WindowStartupLocation = options.WindowStartupLocation;
		ShowActivated = options.ShowActivated;
		ShowInTaskbar = options.ShowInTaskbar;
		Topmost = options.Topmost;

		Classes.Add(ModalResourceKeys.ModalWindowStyleClass);
		AddClasses(Classes, options.WindowStyleClasses);

		RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.HighQuality);

		Content = content;

		AddHandler(KeyDownEvent, HandlePreviewKeyDown, RoutingStrategies.Tunnel);

		Opened += (_, _) =>
		{
			ModalPresenter.FocusInitial(root: this, content);

			FitToScreen();

			options.Opened?.Invoke();
		};
	}

	/// <summary>Shows the window with its owner, as a modal dialog or beside the other windows.</summary>
	/// <param name="owner">The window that owns this one, or <see langword="null"/> for none.</param>
	/// <param name="blocks">Whether the caller waits for the dialog, which Avalonia never does, so the flag has nothing to select.</param>
	/// <param name="reportFault">Receives the exception of a dialog that opens later, which Avalonia never does.</param>
	internal void ShowWindow(Window? owner, bool blocks, Action<Exception> reportFault)
	{
		Icon = _options.ShowTitleBarIcon ? owner?.Icon : null;

		if (owner is null && WindowStartupLocation == WindowStartupLocation.CenterOwner)
			WindowStartupLocation = WindowStartupLocation.CenterScreen;

		if (owner is not null && _options.IsModal)
			_ = ShowDialog(owner);
		else
			Show();
	}

	/// <summary>Whether the dialog opens after the call returned, which an Avalonia dialog does not.</summary>
	internal bool OpensLater(bool blocks) => false;

	// The default button of the window answers Enter by itself, so the key only tells the content first, as the overlay does.
	private void HandlePreviewKeyDown(object? sender, KeyEventArgs e)
	{
		if (e.Key != Key.Enter)
			return;

		object? focused = FocusManager?.GetFocusedElement();

		if (!ModalButtonBehavior.KeepsEnter(focused))
			_ = ModalButtonBehavior.NotifyAccepting(this, _content, focused);
	}

	private static void AddClasses(Classes classes, string? names)
	{
		if (names is not null)
			classes.AddRange(names.Split(' ', StringSplitOptions.RemoveEmptyEntries));
	}

	// The window sizes itself to its content, so only its position moves: a window that opened partly off the screen comes back onto it.
	private void FitToScreen()
	{
		ScreenDescriptor[] screens =
		[
			.. Screens.All.Select(screen => new ScreenDescriptor(
				new WindowBounds(screen.WorkingArea.X, screen.WorkingArea.Y, screen.WorkingArea.Width, screen.WorkingArea.Height),
				screen.IsPrimary
			)),
		];

		if (screens.Length == 0)
			return;

		WindowFitPlan plan = WindowFitPlanner.Plan(new WindowFitRequest { Bounds = this.GetBounds(), Screens = screens });

		if (plan.WasAdjusted)
			Position = new PixelPoint(plan.Bounds.X, plan.Bounds.Y);
	}
}
