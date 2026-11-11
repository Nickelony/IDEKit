using System.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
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

	/// <summary>Shows a message box with a preset set of buttons and blocks until the person closes it.</summary>
	/// <inheritdoc cref="ShowAsync(Window?, object, string?, MessageBoxButtons, MessageBoxIcon, MessageBoxDefaultButton, MessageBoxWindowOptions?)" path="/param|/returns|/exception"/>
	/// <remarks>
	/// The box is a modal dialog, so the call
	/// returns the outcome itself, as <see cref="System.Windows.MessageBox.Show(string)"/> does. It shares its body with <c>ShowAsync</c> and differs
	/// only in handing back the outcome instead of the completed task.
	/// </remarks>
	public static MessageBoxOutcome Show(
		Window? owner,
		object message,
		string? caption = null,
		MessageBoxButtons buttons = MessageBoxButtons.OK,
		MessageBoxIcon icon = MessageBoxIcon.None,
		MessageBoxDefaultButton defaultButton = MessageBoxDefaultButton.None,
		MessageBoxWindowOptions? options = null
	)
	{
		return Complete(ShowAsync(owner, message, caption, buttons, icon, defaultButton, options));
	}

	/// <summary>
	/// Shows a message box with the host's own buttons and the options of <see cref="DefaultOptions"/>, and blocks until the person closes it.
	/// </summary>
	/// <inheritdoc cref="ShowAsync{TOutcome}(Window?, object, string?, MessageBoxIcon, IReadOnlyList{MessageBoxButton{TOutcome}}, MessageBoxWindowOptions?)" path="/typeparam|/param[not(@name='options')]|/returns"/>
	/// <exception cref="ArgumentNullException"><paramref name="message"/> or <paramref name="buttons"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="icon"/> is not a defined value.</exception>
	public static TOutcome Show<TOutcome>(
		Window? owner,
		object message,
		string? caption,
		MessageBoxIcon icon,
		IReadOnlyList<MessageBoxButton<TOutcome>> buttons
	)
		where TOutcome : struct
	{
		return Complete(ShowAsync(owner, message, caption, icon, buttons));
	}

	/// <summary>Shows a message box with the host's own buttons and blocks until the person closes it.</summary>
	/// <inheritdoc cref="ShowAsync{TOutcome}(Window?, object, string?, MessageBoxIcon, IReadOnlyList{MessageBoxButton{TOutcome}}, MessageBoxWindowOptions?)" path="/typeparam|/param|/returns|/exception"/>
	public static TOutcome Show<TOutcome>(
		Window? owner,
		object message,
		string? caption,
		MessageBoxIcon icon,
		IReadOnlyList<MessageBoxButton<TOutcome>> buttons,
		MessageBoxWindowOptions? options
	)
		where TOutcome : struct
	{
		return Complete(ShowAsync(owner, message, caption, icon, buttons, options));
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

	// ShowDialog returns only after the window closed, so the task of a modal box is complete and this never waits.
	private static TOutcome Complete<TOutcome>(Task<TOutcome> task)
		where TOutcome : struct
	{
		return task.GetAwaiter().GetResult();
	}

	private static Window? FindOwner(MessageBoxWindowOptions options)
	{
		if (options.OwnerHandle != 0)
			return null;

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
		else if (_options.OwnerHandle != 0 && MessageBoxIconInterop.IsWindow(_options.OwnerHandle))
			new WindowInteropHelper(this).Owner = _options.OwnerHandle;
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
