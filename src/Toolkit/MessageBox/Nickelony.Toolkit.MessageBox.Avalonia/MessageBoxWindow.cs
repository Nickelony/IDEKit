using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace Nickelony.Toolkit.MessageBox.Avalonia;

public sealed partial class MessageBoxWindow
{
	private readonly MessageBoxWindowOptions _options;

	internal MessageBoxWindow(MessageBoxContent content, string? caption, MessageBoxWindowOptions options)
	{
		_options = options;

		Title = caption ?? string.Empty;
		CanResize = false;
		SizeToContent = SizeToContent.WidthAndHeight;
		WindowStartupLocation = options.WindowStartupLocation;
		ShowInTaskbar = options.ShowInTaskbar;
		Topmost = options.Topmost;

		Classes.Add(MessageBoxResourceKeys.MessageBoxWindowStyleClass);
		AddClasses(Classes, options.WindowStyleOverrideKey);

		RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.HighQuality);

		Content = content;

		content.CloseHost = Close;

		Closed += (_, _) => content.Dismiss();
		Opened += (_, _) => _ = content.FocusInput();
	}

	private static bool IsShown(Window window) => window.IsVisible;

	private static void AddClasses(Classes classes, string? names)
	{
		if (names is not null)
			classes.AddRange(names.Split(' ', StringSplitOptions.RemoveEmptyEntries));
	}

	internal void ShowWindow(Window? owner, bool isModal)
	{
		Icon = _options.ShowTitleBarIcon ? owner?.Icon : null;

		if (owner is null && WindowStartupLocation == WindowStartupLocation.CenterOwner)
			WindowStartupLocation = WindowStartupLocation.CenterScreen;

		if (owner is not null && isModal)
			_ = ShowDialog(owner);
		else
			Show();
	}
}
