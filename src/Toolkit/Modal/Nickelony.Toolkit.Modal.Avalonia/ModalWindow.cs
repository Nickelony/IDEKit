using Avalonia;
using Avalonia.Controls;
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
	private readonly ModalOptions _options;

	internal ModalWindow(object content, string? caption, ModalOptions options)
	{
		_options = options;

		Title = caption ?? string.Empty;
		Focusable = true;
		CanResize = false;
		SizeToContent = SizeToContent.WidthAndHeight;
		WindowStartupLocation = options.WindowStartupLocation;
		ShowInTaskbar = options.ShowInTaskbar;
		Topmost = options.Topmost;

		Classes.Add(ModalResourceKeys.ModalWindowStyleClass);
		AddClasses(Classes, options.WindowStyleOverrideKey);

		RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.HighQuality);

		Content = content;

		Opened += (_, _) =>
		{
			ModalPresenter.FocusInitial(root: this, content);

			FitToScreen();

			options.Opened?.Invoke();
		};
	}

	/// <summary>Shows the window with its owner, as a modal dialog or beside the other windows.</summary>
	/// <param name="owner">The window that owns this one, or <see langword="null"/> for none.</param>
	internal void ShowWindow(Window? owner)
	{
		Icon = _options.ShowTitleBarIcon ? owner?.Icon : null;

		if (owner is null && WindowStartupLocation == WindowStartupLocation.CenterOwner)
			WindowStartupLocation = WindowStartupLocation.CenterScreen;

		if (owner is not null && _options.IsModal)
			_ = ShowDialog(owner);
		else
			Show();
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
