using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using IconImage = Avalonia.Media.IImage;

namespace Nickelony.Toolkit.MessageBox.Avalonia;

public sealed partial class MessageBoxWindow
{
	private MessageBoxWindow(object message, string? caption, MessageBoxIcon icon, MessageBoxWindowOptions options)
	{
		_options = options;

		Title = caption ?? string.Empty;
		CanResize = false;
		SizeToContent = SizeToContent.WidthAndHeight;
		Padding = options.WindowPadding;
		WindowStartupLocation = options.WindowStartupLocation;
		ShowInTaskbar = options.ShowInTaskbar;
		Topmost = options.Topmost;

		Classes.Add(WindowStyleKey);
		AddClasses(Classes, options.WindowStyleOverrideKey);

		RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.HighQuality);

		PathIcon = new PathIcon
		{
			Width = options.MaxIconWidth,
			Height = options.MaxIconHeight,
			IsVisible = false,
		};

		ImageIcon = new Image { IsVisible = false };

		IconGrid = new Grid
		{
			Width = options.MaxIconWidth,
			Height = options.MaxIconHeight,
			MaxWidth = options.MaxIconWidth,
			MaxHeight = options.MaxIconHeight,
			HorizontalAlignment = options.HorizontalIconAlignment,
			VerticalAlignment = options.VerticalIconAlignment,
			Children = { PathIcon, ImageIcon },
		};

		ShowIcon(icon);

		MessageHost = new Border
		{
			HorizontalAlignment = options.HorizontalMessageAlignment,
			VerticalAlignment = options.VerticalMessageAlignment,
			Child = CreateMessage(message, options.MaxTextWidth),
		};

		MessagePanel = new StackPanel
		{
			HorizontalAlignment = options.HorizontalMessagePanelAlignment,
			VerticalAlignment = options.VerticalMessagePanelAlignment,
			Orientation = options.MessagePanelOrientation,
			Spacing = options.IconToMessageSpacing,
			Children = { IconGrid, MessageHost },
		};

		ButtonsPanel = new StackPanel
		{
			HorizontalAlignment = options.HorizontalButtonsPanelAlignment,
			VerticalAlignment = options.VerticalButtonsPanelAlignment,
			Orientation = options.ButtonsPanelOrientation,
			Spacing = options.ButtonSpacing,
		};

		DialogPanel = new StackPanel
		{
			Orientation = options.DialogContentOrientation,
			Spacing = options.MessagePanelToButtonsPanelSpacing,
			Children = { MessagePanel, ButtonsPanel },
		};

		Content = DialogPanel;
	}

	internal StackPanel DialogPanel { get; }

	internal StackPanel MessagePanel { get; }

	internal Grid IconGrid { get; }

	internal PathIcon PathIcon { get; }

	internal Image ImageIcon { get; }

	internal Border MessageHost { get; }

	internal StackPanel ButtonsPanel { get; }

	private static bool IsShown(Window window) => window.IsVisible;

	private static Window? FindOwner()
	{
		if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
			return null;

		return ChooseOwner(desktop.Windows, desktop.MainWindow);
	}

	private Button CreateButton(object content, MessageBoxButtonRoles roles, string? styleKey)
	{
		var button = new Button
		{
			MinWidth = _options.MinButtonWidth,
			MinHeight = _options.MinButtonHeight,
			HorizontalContentAlignment = _options.HorizontalButtonContentAlignment,
			VerticalContentAlignment = _options.VerticalButtonContentAlignment,
			Content = content,
			IsDefault = roles.HasFlag(MessageBoxButtonRoles.Default),
			IsCancel = roles.HasFlag(MessageBoxButtonRoles.Cancel),
		};

		button.Classes.Add(ButtonStyleKey);

		AddClasses(button.Classes, _options.ButtonStyleOverrideKey);
		AddClasses(button.Classes, styleKey);

		return button;
	}

	private static void AddClasses(Classes classes, string? names)
	{
		if (names is not null)
			classes.AddRange(names.Split(' ', StringSplitOptions.RemoveEmptyEntries));
	}

	private void AddToButtonsPanel(Button button, bool isLast) => ButtonsPanel.Children.Add(button);

	private void ShowWindow(Window? owner, bool isModal)
	{
		Icon = _options.ShowTitleBarIcon ? owner?.Icon : null;

		if (owner is null && WindowStartupLocation == WindowStartupLocation.CenterOwner)
			WindowStartupLocation = WindowStartupLocation.CenterScreen;

		if (owner is not null && isModal)
			_ = ShowDialog(owner);
		else
			Show();
	}

	// An image of the host wins, then the override of the icon, and the path icon is the last resort.
	private void ShowIcon(MessageBoxIcon icon)
	{
		if (_options.CustomIcon is { } customIcon)
		{
			ShowImage(customIcon);
		}
		else if (icon == MessageBoxIcon.None)
		{
			IconGrid.IsVisible = false;
		}
		else if (OverrideOf(icon) is { } overridden)
		{
			ShowImage(overridden);
		}
		else
		{
			PathIcon.Data = PathGeometryOf(icon);
			PathIcon.Foreground = PathBrushOf(icon);
			PathIcon.IsVisible = true;
		}
	}

	private void ShowImage(IconImage image)
	{
		ImageIcon.Source = image;
		ImageIcon.IsVisible = true;
	}

	private Geometry PathGeometryOf(MessageBoxIcon icon)
	{
		return icon switch
		{
			MessageBoxIcon.Question => _options.QuestionPathIconGeometry,
			MessageBoxIcon.Error => _options.ErrorPathIconGeometry,
			MessageBoxIcon.Warning => _options.WarningPathIconGeometry,
			_ => _options.InformationPathIconGeometry,
		};
	}

	private IBrush PathBrushOf(MessageBoxIcon icon)
	{
		return icon switch
		{
			MessageBoxIcon.Question => _options.QuestionPathIconBrush,
			MessageBoxIcon.Error => _options.ErrorPathIconBrush,
			MessageBoxIcon.Warning => _options.WarningPathIconBrush,
			_ => _options.InformationPathIconBrush,
		};
	}

	private IconImage? OverrideOf(MessageBoxIcon icon)
	{
		return icon switch
		{
			MessageBoxIcon.Question => _options.QuestionIconOverride,
			MessageBoxIcon.Error => _options.ErrorIconOverride,
			MessageBoxIcon.Warning => _options.WarningIconOverride,
			_ => _options.InformationIconOverride,
		};
	}
}
