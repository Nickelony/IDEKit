using System.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using IconImage = System.Windows.Media.ImageSource;
using PathShape = System.Windows.Shapes.Path;

namespace Nickelony.Toolkit.MessageBox.Wpf;

public sealed partial class MessageBoxWindow
{
	private readonly MessageBoxIcon _icon;

	private MessageBoxWindow(object message, string? caption, MessageBoxIcon icon, MessageBoxWindowOptions options)
	{
		_options = options;
		_icon = options.CustomIcon is null ? icon : MessageBoxIcon.None;

		Title = caption ?? string.Empty;
		ResizeMode = ResizeMode.NoResize;
		Padding = options.WindowPadding;
		WindowStartupLocation = options.WindowStartupLocation;
		ShowInTaskbar = options.ShowInTaskbar;
		Topmost = options.Topmost;

		SetResourceReference(StyleProperty, options.WindowStyleOverrideKey ?? WindowStyleKey);

		RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);

		PathIcon = new PathShape { Stretch = Stretch.Uniform, Visibility = Visibility.Collapsed };
		ImageIcon = new Image { Visibility = Visibility.Collapsed };

		IconGrid = new Grid
		{
			Width = options.MaxIconWidth,
			Height = options.MaxIconHeight,
			MaxWidth = options.MaxIconWidth,
			MaxHeight = options.MaxIconHeight,
			HorizontalAlignment = options.HorizontalIconAlignment,
			VerticalAlignment = options.VerticalIconAlignment,
			Margin = SpacingAfter(options.MessagePanelOrientation, options.IconToMessageSpacing),
			UseLayoutRounding = true,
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
			Margin = options.MessagePanelPadding,
			HorizontalAlignment = options.HorizontalMessagePanelAlignment,
			VerticalAlignment = options.VerticalMessagePanelAlignment,
			Orientation = options.MessagePanelOrientation,
			Children = { IconGrid, MessageHost },
		};

		ButtonsPanel = new StackPanel
		{
			HorizontalAlignment = options.HorizontalButtonsPanelAlignment,
			VerticalAlignment = options.VerticalButtonsPanelAlignment,
			Orientation = options.ButtonsPanelOrientation,
		};

		ButtonsBar = new Border
		{
			Padding = options.ButtonsPanelPadding,
			Background = options.ButtonsPanelBackground,
			Child = ButtonsPanel,
		};

		DialogPanel = new StackPanel { Orientation = options.DialogContentOrientation, Children = { MessagePanel, ButtonsBar } };

		Content = DialogPanel;

		SourceInitialized += HandleSourceInitialized;
		IsVisibleChanged += HandleFirstVisible;
	}

	internal StackPanel DialogPanel { get; }

	internal StackPanel MessagePanel { get; }

	internal Grid IconGrid { get; }

	internal PathShape PathIcon { get; }

	internal Image ImageIcon { get; }

	internal Border MessageHost { get; }

	internal Border ButtonsBar { get; }

	internal StackPanel ButtonsPanel { get; }

	private static bool IsShown(Window window) => window.IsLoaded;

	private static Window? FindOwner()
	{
		Application? application = Application.Current;

		if (application is null)
			return null;

		return ChooseOwner(application.Windows.Cast<Window>(), application.MainWindow);
	}

	// A panel has no spacing in WPF, so every child but the last keeps the gap after it as a margin.
	private static Thickness SpacingAfter(Orientation orientation, double spacing)
	{
		return orientation == Orientation.Horizontal
			? new Thickness(left: 0, top: 0, right: spacing, bottom: 0)
			: new Thickness(left: 0, top: 0, right: 0, bottom: spacing);
	}

	private Button CreateButton(object content, MessageBoxButtonRoles roles, string? styleKey)
	{
		var button = new Button
		{
			MinWidth = _options.MinButtonWidth,
			MinHeight = _options.MinButtonHeight,
			Content = content,
			IsDefault = roles.HasFlag(MessageBoxButtonRoles.Default),
			IsCancel = roles.HasFlag(MessageBoxButtonRoles.Cancel),
		};

		string?[] keys = [styleKey, _options.ButtonStyleOverrideKey, ButtonStyleKey];

		foreach (string? key in keys)
		{
			if (key is not null && TryFindResource(key) is Style style)
			{
				button.Style = style;
				break;
			}
		}

		return button;
	}

	private void AddToButtonsPanel(Button button, bool isLast)
	{
		if (!isLast)
			button.Margin = SpacingAfter(_options.ButtonsPanelOrientation, _options.ButtonSpacing);

		ButtonsPanel.Children.Add(button);
	}

	private void ShowWindow(Window? owner, bool isModal)
	{
		Icon = owner?.Icon;

		if (owner is not null)
			Owner = owner;
		else if (WindowStartupLocation == WindowStartupLocation.CenterOwner)
			WindowStartupLocation = WindowStartupLocation.CenterScreen;

		if (isModal)
			_ = ShowDialog();
		else
			Show();
	}

	// An image of the host wins, then the path icon, then the override of the icon, and the system icon is the last resort.
	private void ShowIcon(MessageBoxIcon icon)
	{
		if (_options.CustomIcon is { } customIcon)
		{
			ShowImage(customIcon);
		}
		else if (icon == MessageBoxIcon.None)
		{
			IconGrid.Visibility = Visibility.Collapsed;
		}
		else if (_options.UsePathIcons)
		{
			PathIcon.Data = PathGeometryOf(icon);
			PathIcon.Fill = PathBrushOf(icon);
			PathIcon.Visibility = Visibility.Visible;
		}
		else
		{
			ShowImage(OverrideOf(icon) ?? MessageBoxIconInterop.LoadSystemIcon(icon, (int)_options.MaxIconWidth, (int)_options.MaxIconHeight));
		}
	}

	private void ShowImage(IconImage image)
	{
		ImageIcon.Source = image;
		ImageIcon.Visibility = Visibility.Visible;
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

	private Brush PathBrushOf(MessageBoxIcon icon)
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

	private void HandleSourceInitialized(object? sender, EventArgs e)
	{
		SourceInitialized -= HandleSourceInitialized;

		if (!_options.ShowTitleBarIcon)
			MessageBoxIconInterop.HideTitleBarIcon(this);
	}

	// The size follows the content only once the window is shown, because a custom window style would otherwise be measured too early.
	private void HandleFirstVisible(object sender, DependencyPropertyChangedEventArgs e)
	{
		IsVisibleChanged -= HandleFirstVisible;

		SizeToContent = SizeToContent.WidthAndHeight;

		ChooseSound()?.Play();
	}

	/// <summary>Returns the sound the window plays when it opens, or <see langword="null"/> when it plays none.</summary>
	internal SystemSound? ChooseSound()
	{
		if (!_options.PlaysSound)
			return null;

		SystemSound? ofIcon = _icon switch
		{
			MessageBoxIcon.Error => SystemSounds.Hand,
			MessageBoxIcon.Question => SystemSounds.Question,
			MessageBoxIcon.Warning => SystemSounds.Exclamation,
			MessageBoxIcon.Information => SystemSounds.Asterisk,
			_ => null,
		};

		return _options.SoundOverride ?? ofIcon;
	}
}
