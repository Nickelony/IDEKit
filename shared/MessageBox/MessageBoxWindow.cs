#if AVALONIAMESSAGEBOX
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Presenters;
using Avalonia.Layout;
using Avalonia.Media;
using Element = Avalonia.Controls.Control;
#else
using System.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Element = System.Windows.FrameworkElement;
#endif // AVALONIAMESSAGEBOX

#if AVALONIAMESSAGEBOX

namespace Nickelony.Toolkit.MessageBox.Avalonia;

#else

namespace Nickelony.Toolkit.MessageBox.Wpf;

#endif // AVALONIAMESSAGEBOX

/// <summary>
/// A message box: a window with an icon, a message and a row of buttons, which answers with the outcome of the button the person chose.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="ShowAsync(Window?, object, string?, MessageBoxButtons, MessageBoxIcon, MessageBoxDefaultButton, MessageBoxWindowOptions?)"/> shows
/// a preset set of buttons and answers a <see cref="MessageBoxOutcome"/>. The generic overload shows the host's own buttons and answers the outcome
/// type of the host. The message may be text or any control, and a text message wraps.
/// </para>
/// <para>
/// The window answers the outcome of the button with the cancel role when it closes without a choice, which is how Escape
/// and the close button answer, and answers <see langword="default"/> when no button has that role. The task completes when the window closes.
/// A WPF window opens as a modal dialog and the task is complete when the call returns, whereas an Avalonia window with an owner opens
/// as a dialog too, and one without an owner opens beside the others.
/// </para>
/// </remarks>
public sealed class MessageBoxWindow : Window
{
	/// <summary>The key of the theme style for the window: a WPF resource key, or an Avalonia style class.</summary>
	public static string WindowStyleKey { get; } = "MessageBoxWindow";

	/// <summary>The key of the theme style for every button: a WPF resource key, or an Avalonia style class.</summary>
	public static string ButtonStyleKey { get; } = "MessageBoxButton";

#if AVALONIAMESSAGEBOX
	private const double MessagePanelPadding = 20;
	private const double IconToMessageSpacing = 16;
	private const double MessagePanelToButtonsSpacing = 20;
	private const double ButtonSpacing = 8;
	private const double MinButtonWidth = 100;
	private const double MinButtonHeight = 0;
#else
	private const double MessagePanelPadding = 20;
	private const double ButtonsPanelPadding = 12;
	private const double IconToMessageSpacing = 12;
	private const double ButtonSpacing = 6;
	private const double MinButtonWidth = 75;
	private const double MinButtonHeight = 23;
#endif // AVALONIAMESSAGEBOX

	private const double IconSize = 32;
	private const double MaxTextWidth = 560;

#if !AVALONIAMESSAGEBOX
	private readonly MessageBoxWindowOptions _options;
	private readonly MessageBoxIcon _icon;
#endif // AVALONIAMESSAGEBOX
	private readonly List<Button> _buttons = [];
	private readonly StackPanel _buttonsPanel;

	private MessageBoxWindow(object message, string? caption, MessageBoxIcon icon, MessageBoxWindowOptions options)
	{
		Title = caption ?? string.Empty;
		ShowInTaskbar = false;

		var messagePanel = new StackPanel { Orientation = Orientation.Horizontal };

		if (icon != MessageBoxIcon.None)
			messagePanel.Children.Add(CreateIconGrid(icon));

		messagePanel.Children.Add(CreateMessage(message));

		_buttonsPanel = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };

#if AVALONIAMESSAGEBOX
		CanResize = false;
		SizeToContent = SizeToContent.WidthAndHeight;
		WindowStartupLocation = WindowStartupLocation.CenterOwner;
		Padding = new Thickness(MessagePanelPadding);

		Classes.Add(WindowStyleKey);

		messagePanel.Spacing = IconToMessageSpacing;
		messagePanel.HorizontalAlignment = HorizontalAlignment.Center;
		messagePanel.VerticalAlignment = VerticalAlignment.Center;
		_buttonsPanel.Spacing = ButtonSpacing;

		Content = new StackPanel { Spacing = MessagePanelToButtonsSpacing, Children = { messagePanel, _buttonsPanel } };
#else
		ResizeMode = ResizeMode.NoResize;
		WindowStartupLocation = WindowStartupLocation.CenterOwner;

		SetResourceReference(StyleProperty, WindowStyleKey);
		RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);

		messagePanel.Margin = new Thickness(MessagePanelPadding);
		messagePanel.HorizontalAlignment = HorizontalAlignment.Center;
		messagePanel.VerticalAlignment = VerticalAlignment.Center;

		var buttonsBar = new Border
		{
			Padding = new Thickness(ButtonsPanelPadding),
			Background = SystemColors.ControlBrush,
			Child = _buttonsPanel,
		};

		Content = new StackPanel { Children = { messagePanel, buttonsBar } };

		_options = options;
		_icon = icon;

		SourceInitialized += (_, _) => MessageBoxIconInterop.HideTitleBarIcon(this);
		IsVisibleChanged += HandleFirstVisible;
#endif // AVALONIAMESSAGEBOX
	}

	/// <summary>The buttons of the box, left to right, which a test clicks.</summary>
	internal IReadOnlyList<Button> Buttons => _buttons;

	/// <summary>Shows a message box with a preset set of buttons.</summary>
	/// <param name="owner">The window the box belongs to, or <see langword="null"/> for the active window, and without one the main window.</param>
	/// <param name="message">The message: text, which wraps, or a control.</param>
	/// <param name="caption">The title of the window, or <see langword="null"/> for none.</param>
	/// <param name="buttons">The preset set of buttons.</param>
	/// <param name="icon">The icon beside the message.</param>
	/// <param name="defaultButton">Which button answers Enter.</param>
	/// <param name="options">
	/// The texts of the buttons and the sound, or <see langword="null"/> for <see cref="MessageBoxWindowOptions.Default"/>.
	/// </param>
	/// <returns>The outcome of the button the person chose, or of the cancel button when the window closed without a choice.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="message"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="buttons"/> or <paramref name="defaultButton"/> is not a defined value.
	/// </exception>
	public static Task<MessageBoxOutcome> ShowAsync(
		Window? owner,
		object message,
		string? caption = null,
		MessageBoxButtons buttons = MessageBoxButtons.OK,
		MessageBoxIcon icon = MessageBoxIcon.None,
		MessageBoxDefaultButton defaultButton = MessageBoxDefaultButton.None,
		MessageBoxWindowOptions? options = null
	)
	{
		ArgumentNullException.ThrowIfNull(message);

		options ??= MessageBoxWindowOptions.Default;

		return ShowAsync(owner, message, caption, icon, buttons: MessageBoxButtonFactory.Create(buttons, defaultButton, options.Labels), options);
	}

	/// <summary>Shows a message box with the host's own buttons.</summary>
	/// <typeparam name="TOutcome">The outcome type of the host's buttons.</typeparam>
	/// <param name="owner">The window the box belongs to, or <see langword="null"/> for the active window, and without one the main window.</param>
	/// <param name="message">The message: text, which wraps, or a control.</param>
	/// <param name="caption">The title of the window, or <see langword="null"/> for none.</param>
	/// <param name="icon">The icon beside the message.</param>
	/// <param name="buttons">The buttons, left to right.</param>
	/// <param name="options">The sound, or <see langword="null"/> for <see cref="MessageBoxWindowOptions.Default"/>.</param>
	/// <returns>The outcome of the button the person chose, or of the cancel button when the window closed without a choice.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="message"/> or <paramref name="buttons"/> is <see langword="null"/>.</exception>
	public static Task<TOutcome> ShowAsync<TOutcome>(
		Window? owner,
		object message,
		string? caption,
		MessageBoxIcon icon,
		IReadOnlyList<MessageBoxButton<TOutcome>> buttons,
		MessageBoxWindowOptions? options
	)
		where TOutcome : struct
	{
		ArgumentNullException.ThrowIfNull(message);
		ArgumentNullException.ThrowIfNull(buttons);

		if (!Enum.IsDefined(icon))
			throw new ArgumentOutOfRangeException(nameof(icon));

		return Create(message, caption, icon, options).PresentAsync(owner ?? FindOwner(), buttons, isModal: true);
	}

	/// <summary>Creates the window without showing it, so a test presents it as a window that does not block.</summary>
	internal static MessageBoxWindow Create(object message, string? caption, MessageBoxIcon icon, MessageBoxWindowOptions? options) =>
		new(message, caption, icon, options: options ?? MessageBoxWindowOptions.Default);

	/// <summary>Adds the buttons, shows the window and returns the task that completes when it closes.</summary>
	internal Task<TOutcome> PresentAsync<TOutcome>(Window? owner, IReadOnlyList<MessageBoxButton<TOutcome>> buttons, bool isModal)
		where TOutcome : struct
	{
		TOutcome? chosen = null;
		TOutcome? cancel = null;

		foreach (MessageBoxButton<TOutcome> definition in buttons)
		{
			if (definition.Roles.HasFlag(MessageBoxButtonRoles.Cancel))
				cancel ??= definition.Outcome;

			MessageBoxButton<TOutcome> captured = definition;
			Button button = CreateButton(captured);

			button.Click += (_, _) =>
			{
				chosen = captured.Outcome;
				Close();
			};

			_buttons.Add(button);
			AddToButtonsPanel(button, isLast: _buttons.Count == buttons.Count);
		}

		var completion = new TaskCompletionSource<TOutcome>(TaskCreationOptions.RunContinuationsAsynchronously);

		Closed += (_, _) => completion.TrySetResult(chosen ?? cancel ?? default);

#if AVALONIAMESSAGEBOX
		Icon = owner?.Icon;

		if (owner is not null && isModal)
			_ = ShowDialog(owner);
		else
			Show();
#else
		Icon = owner?.Icon;

		if (owner is not null)
			Owner = owner;
		else
			WindowStartupLocation = WindowStartupLocation.CenterScreen;

		if (isModal)
			_ = ShowDialog();
		else
			Show();
#endif // AVALONIAMESSAGEBOX

		return completion.Task;
	}

	private static Element CreateMessage(object message)
	{
		if (message is string text)
		{
			return new TextBlock
			{
				Text = text,
				TextWrapping = TextWrapping.Wrap,
				MaxWidth = MaxTextWidth,
				VerticalAlignment = VerticalAlignment.Center,
			};
		}

		return new ContentPresenter { Content = message, VerticalAlignment = VerticalAlignment.Center };
	}

	private Button CreateButton<TOutcome>(MessageBoxButton<TOutcome> definition)
		where TOutcome : struct
	{
		var button = new Button
		{
			MinWidth = MinButtonWidth,
			MinHeight = MinButtonHeight,
			Content = definition.Content,
			IsDefault = definition.Roles.HasFlag(MessageBoxButtonRoles.Default),
			IsCancel = definition.Roles.HasFlag(MessageBoxButtonRoles.Cancel),
		};

#if AVALONIAMESSAGEBOX
		button.HorizontalContentAlignment = HorizontalAlignment.Center;
		button.VerticalContentAlignment = VerticalAlignment.Center;

		button.Classes.Add(ButtonStyleKey);

		if (definition.StyleKey is not null)
			button.Classes.Add(definition.StyleKey);
#else
		if (definition.StyleKey is not null && TryFindResource(definition.StyleKey) is Style given)
			button.Style = given;
		else if (TryFindResource(ButtonStyleKey) is Style themed)
			button.Style = themed;
#endif // AVALONIAMESSAGEBOX

		return button;
	}

	private void AddToButtonsPanel(Button button, bool isLast)
	{
#if AVALONIAMESSAGEBOX
		_buttonsPanel.Children.Add(button);
#else
		// A panel has no spacing in WPF, so every button but the last keeps the gap to its right.
		if (!isLast)
			button.Margin = new Thickness(left: 0, top: 0, right: ButtonSpacing, bottom: 0);

		_buttonsPanel.Children.Add(button);
#endif // AVALONIAMESSAGEBOX
	}

	private static Window? FindOwner()
	{
#if AVALONIAMESSAGEBOX
		if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
			return null;

		return ChooseOwner(desktop.Windows, desktop.MainWindow);
#else
		Application? application = Application.Current;

		if (application is null)
			return null;

		return ChooseOwner(application.Windows.Cast<Window>(), application.MainWindow);
#endif // AVALONIAMESSAGEBOX
	}

	/// <summary>Picks the active window, or else the main window when it is shown, because a window that is not shown cannot own a dialog.</summary>
	internal static Window? ChooseOwner(IEnumerable<Window> windows, Window? mainWindow)
	{
		Window? active = windows.FirstOrDefault(window => window.IsActive);

#if AVALONIAMESSAGEBOX
		return active ?? (mainWindow is { IsVisible: true } ? mainWindow : null);
#else
		return active ?? (mainWindow is { IsLoaded: true } ? mainWindow : null);
#endif // AVALONIAMESSAGEBOX
	}

#if !AVALONIAMESSAGEBOX
	// The size follows the content only once the window is shown, because a custom window style would otherwise be measured too early.
	private void HandleFirstVisible(object sender, DependencyPropertyChangedEventArgs e)
	{
		IsVisibleChanged -= HandleFirstVisible;

		SizeToContent = SizeToContent.WidthAndHeight;

		if (_options.PlaysSound)
			PlaySystemSound(_icon);
	}

	private static void PlaySystemSound(MessageBoxIcon icon)
	{
		switch (icon)
		{
			case MessageBoxIcon.Error:
				SystemSounds.Hand.Play();
				break;

			case MessageBoxIcon.Question:
				SystemSounds.Question.Play();
				break;

			case MessageBoxIcon.Warning:
				SystemSounds.Exclamation.Play();
				break;

			case MessageBoxIcon.Information:
				SystemSounds.Asterisk.Play();
				break;
		}
	}
#endif // AVALONIAMESSAGEBOX

	private static Grid CreateIconGrid(MessageBoxIcon icon)
	{
		var grid = new Grid
		{
			Width = IconSize,
			Height = IconSize,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
		};

#if AVALONIAMESSAGEBOX
		grid.Children.Add(MessageBoxGlyphs.Create(icon, IconSize));
#else
		grid.UseLayoutRounding = true;
		grid.Margin = new Thickness(left: 0, top: 0, right: IconToMessageSpacing, bottom: 0);

		grid.Children.Add(new Image { Source = MessageBoxIconInterop.LoadSystemIcon(icon, (int)IconSize) });
#endif // AVALONIAMESSAGEBOX

		return grid;
	}
}
