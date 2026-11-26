using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Nickelony.Toolkit.Windowing;
using Nickelony.Toolkit.Windowing.Wpf;

namespace Nickelony.Toolkit.Modal.Wpf;

/// <summary>The window that shows a modal when the presentation is a window.</summary>
/// <remarks>
/// The window is internal because a host reaches it through <see cref="ModalPresenter"/> and styles it through
/// <see cref="ModalResourceKeys.ModalWindowStyle"/>.
/// </remarks>
internal sealed class ModalWindow : Window
{
	private readonly object _content;
	private readonly ModalOptions _options;

	private bool _isClosed;

	internal ModalWindow(object content, string? caption, ModalOptions options)
	{
		_content = content;
		_options = options;

		Title = caption ?? string.Empty;
		Focusable = true;
		ResizeMode = options.CanResize ? ResizeMode.CanResize : ResizeMode.NoResize;
		MinWidth = options.MinWidth;
		MinHeight = options.MinHeight;
		WindowStartupLocation = options.WindowStartupLocation;
		ShowInTaskbar = options.ShowInTaskbar;
		Topmost = options.Topmost;

		SetResourceReference(StyleProperty, options.WindowStyleOverrideKey ?? (object)ModalResourceKeys.ModalWindowStyle);

		RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);

		Content = content;

		Loaded += (_, _) => ModalPresenter.FocusInitial(root: this, content);
		PreviewKeyDown += HandlePreviewKeyDown;
		SourceInitialized += HandleSourceInitialized;
		IsVisibleChanged += HandleFirstVisible;
	}

	/// <summary>Shows the window with its owner, as a modal dialog or beside the other windows.</summary>
	/// <param name="owner">
	/// The WPF window that owns this one, or <see langword="null"/> to take the native owner of the options, if any.
	/// </param>
	/// <param name="blocks">
	/// Whether a modal dialog runs its loop in this call, which returns when the window closes; otherwise, the dialog opens
	/// from the dispatcher after the call returns.
	/// </param>
	/// <param name="reportFault">
	/// Receives the exception of a dialog that fails to open from the dispatcher, which no caller is left to receive.
	/// </param>
	internal void ShowWindow(Window? owner, bool blocks, Action<Exception> reportFault)
	{
		Icon = owner?.Icon;

		if (owner is not null)
			Owner = owner;
		else if (_options.OwnerHandle != 0 && ModalInterop.IsWindow(_options.OwnerHandle))
			new WindowInteropHelper(this).Owner = _options.OwnerHandle;
		else if (WindowStartupLocation == WindowStartupLocation.CenterOwner)
			WindowStartupLocation = WindowStartupLocation.CenterScreen;

		if (!_options.IsModal)
			Show();
		else if (blocks)
			_ = ShowDialog();
		else
			_ = Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(() => ShowDeferredDialog(reportFault)));
	}

	/// <inheritdoc/>
	protected override void OnClosed(EventArgs e)
	{
		_isClosed = true;
		base.OnClosed(e);
	}

	/// <summary>Whether the dialog opens from the dispatcher after the call returned, so its failures cannot reach the caller.</summary>
	/// <param name="blocks">Whether the caller waits for the dialog.</param>
	internal bool OpensLater(bool blocks) => _options.IsModal && !blocks;

	// A dialog that opens from the dispatcher finds the window closed when the session ended in between, which leaves nothing to show.
	private void ShowDeferredDialog(Action<Exception> reportFault)
	{
		if (_isClosed)
			return;

		try
		{
			_ = ShowDialog();
		}
		catch (Exception exception)
		{
			reportFault(exception);
		}
	}

	// The default button of the window answers Enter by itself, so the key only tells the content first, as the overlay does.
	private void HandlePreviewKeyDown(object sender, KeyEventArgs e)
	{
		if (e.Key != Key.Enter)
			return;

		IInputElement? focused = Keyboard.FocusedElement;

		if (!ModalButtonBehavior.KeepsEnter(focused))
			_ = ModalButtonBehavior.NotifyAccepting(this, _content, focused);
	}

	private void HandleSourceInitialized(object? sender, EventArgs e)
	{
		SourceInitialized -= HandleSourceInitialized;

		if (!_options.ShowTitleBarIcon)
			ModalInterop.HideTitleBarIcon(this);
	}

	// The size follows the content only once the window is shown, because a custom window style would otherwise be measured too early.
	private void HandleFirstVisible(object sender, DependencyPropertyChangedEventArgs e)
	{
		IsVisibleChanged -= HandleFirstVisible;

		SizeToContent = SizeToContent.WidthAndHeight;

		FitToScreen();

		_options.Opened?.Invoke();
	}

	// The window has its final size once the content is measured, so a window that grew past the screen or off its edge comes back onto the
	// monitor, and a window centered on its owner is centered again over the size it has now.
	private void FitToScreen()
	{
		UpdateLayout();

		WindowBounds? centerOver = Owner is not null && WindowStartupLocation == WindowStartupLocation.CenterOwner ? Owner.GetBounds() : null;

		_ = this.FitToScreens(this.GetBounds(), centerOver);
	}
}
