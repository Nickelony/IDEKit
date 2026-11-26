using System.Media;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Nickelony.Toolkit.Modal;

namespace Nickelony.Toolkit.MessageBox.Wpf;

public sealed partial class MessageBoxWindow
{
	private readonly MessageBoxWindowOptions _options;
	private readonly SystemSound? _sound;

	internal MessageBoxWindow(MessageBoxContent content, string? caption, MessageBoxWindowOptions options, SystemSound? sound)
	{
		_options = options;
		_sound = sound;

		Title = caption ?? string.Empty;
		ResizeMode = ResizeMode.NoResize;
		WindowStartupLocation = options.WindowStartupLocation;
		ShowInTaskbar = options.ShowInTaskbar;
		Topmost = options.Topmost;

		SetResourceReference(StyleProperty, options.WindowStyleOverrideKey ?? (object)MessageBoxResourceKeys.MessageBoxWindowStyle);

		RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);

		Content = content;

		content.CloseHost = Close;

		Closed += (_, _) => content.Dismiss();
		Loaded += (_, _) => _ = content.FocusInput();
		SourceInitialized += HandleSourceInitialized;
		IsVisibleChanged += HandleFirstVisible;
	}

	/// <summary>Shows a message box with a preset set of buttons and blocks until the user closes it.</summary>
	/// <inheritdoc cref="ShowAsync(Window?, object, string?, MessageBoxButtons, MessageBoxIcon, MessageBoxDefaultButton, MessageBoxWindowOptions?, MessageBoxInput?)" path="/param|/returns|/exception"/>
	/// <exception cref="InvalidOperationException">
	/// The options select the overlay presentation, which only <c>ShowAsync</c> supports.
	/// </exception>
	/// <remarks>
	/// The box is a modal dialog, so the call
	/// returns the outcome itself, as <see cref="System.Windows.MessageBox.Show(string)"/> does. It shares its body
	/// with <c>ShowAsync</c> and differs only in handing back the outcome instead of the completed task.
	/// </remarks>
	public static MessageBoxOutcome Show(
		Window? owner,
		object message,
		string? caption = null,
		MessageBoxButtons buttons = MessageBoxButtons.OK,
		MessageBoxIcon icon = MessageBoxIcon.None,
		MessageBoxDefaultButton defaultButton = MessageBoxDefaultButton.None,
		MessageBoxWindowOptions? options = null,
		MessageBoxInput? input = null
	)
	{
		ArgumentNullException.ThrowIfNull(message);

		RejectOverlay(options);

		return Complete(ShowAsync(owner, message, caption, buttons, icon, defaultButton, options, input));
	}

	/// <summary>Shows a message box with a text field below its message and blocks until the user closes it.</summary>
	/// <inheritdoc cref="PromptAsync(Window?, object, string?, MessageBoxIcon, MessageBoxPromptOptions?, MessageBoxWindowOptions?)" path="/param|/returns|/exception|/remarks"/>
	/// <exception cref="InvalidOperationException">
	/// The options select the overlay presentation, which only <c>PromptAsync</c> supports.
	/// </exception>
	public static MessageBoxPromptResult Prompt(
		Window? owner,
		object message,
		string? caption = null,
		MessageBoxIcon icon = MessageBoxIcon.None,
		MessageBoxPromptOptions? prompt = null,
		MessageBoxWindowOptions? options = null
	)
	{
		ArgumentNullException.ThrowIfNull(message);

		RejectOverlay(options);

		return Complete(PromptAsync(owner, message, caption, icon, prompt, options));
	}

	/// <summary>
	/// Shows a message box with the host's own buttons and the options of <see cref="DefaultOptions"/>,
	/// and blocks until the user closes it.
	/// </summary>
	/// <inheritdoc cref="ShowAsync{TOutcome}(Window?, object, string?, MessageBoxIcon, IReadOnlyList{MessageBoxButton{TOutcome}}, MessageBoxWindowOptions?, MessageBoxInput?)" path="/typeparam|/param[not(@name='options' or @name='input')]|/returns"/>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="message"/> or <paramref name="buttons"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="icon"/> is not a defined value.</exception>
	/// <exception cref="InvalidOperationException">
	/// The options of <see cref="DefaultOptions"/> select the overlay presentation.
	/// </exception>
	public static TOutcome Show<TOutcome>(
		Window? owner,
		object message,
		string? caption,
		MessageBoxIcon icon,
		IReadOnlyList<MessageBoxButton<TOutcome>> buttons
	)
		where TOutcome : struct
	{
		return Show(owner, message, caption, icon, buttons, options: null);
	}

	/// <summary>Shows a message box with the host's own buttons and blocks until the user closes it.</summary>
	/// <inheritdoc cref="ShowAsync{TOutcome}(Window?, object, string?, MessageBoxIcon, IReadOnlyList{MessageBoxButton{TOutcome}}, MessageBoxWindowOptions?)" path="/typeparam|/param|/returns|/exception"/>
	/// <exception cref="InvalidOperationException">
	/// The options select the overlay presentation, which only <c>ShowAsync</c> supports.
	/// </exception>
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
		return Show(owner, message, caption, icon, buttons, options, input: null);
	}

	/// <summary>
	/// Shows a message box with the host's own buttons and a control of the host below its message,
	/// and blocks until the user closes it.
	/// </summary>
	/// <inheritdoc cref="ShowAsync{TOutcome}(Window?, object, string?, MessageBoxIcon, IReadOnlyList{MessageBoxButton{TOutcome}}, MessageBoxWindowOptions?, MessageBoxInput?)" path="/typeparam|/param|/returns|/exception"/>
	/// <exception cref="InvalidOperationException">
	/// The options select the overlay presentation, which only <c>ShowAsync</c> supports.
	/// </exception>
	public static TOutcome Show<TOutcome>(
		Window? owner,
		object message,
		string? caption,
		MessageBoxIcon icon,
		IReadOnlyList<MessageBoxButton<TOutcome>> buttons,
		MessageBoxWindowOptions? options,
		MessageBoxInput? input
	)
		where TOutcome : struct
	{
		ArgumentNullException.ThrowIfNull(message);
		ArgumentNullException.ThrowIfNull(buttons);

		RejectOverlay(options);

		return Complete(ShowAsync(owner, message, caption, icon, buttons, options, input));
	}

	private static bool IsShown(Window window) => window.IsLoaded;

	// An overlay cannot run a modal loop on the thread of its caller, so the blocking call is a window only.
	private static void RejectOverlay(MessageBoxWindowOptions? options)
	{
		if ((options ?? DefaultOptions).Presentation == ModalPresentationMode.Overlay)
			throw new InvalidOperationException("The overlay presentation shows through ShowAsync only; Show blocks on a modal window.");
	}

	// ShowDialog returns only after the window closed, so the task of a modal box is complete and this never waits.
	private static TOutcome Complete<TOutcome>(Task<TOutcome> task)
		where TOutcome : struct
	{
		return task.GetAwaiter().GetResult();
	}

	internal void ShowWindow(Window? owner, bool isModal)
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

		_sound?.Play();
	}
}
