using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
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
		ShowActivated = options.ShowActivated;
		ShowInTaskbar = options.ShowInTaskbar;
		Topmost = options.Topmost;

		SetResourceReference(StyleProperty, options.WindowStyleKey ?? (object)ModalResourceKeys.ModalWindowStyle);

		RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);

		Content = content;

		Loaded += HandleLoaded;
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
		else if (_options.NativeOwner is { Kind: NativeWindowKind.Win32 } nativeOwner && ModalInterop.IsWindow(nativeOwner.Handle))
			this.SetOwner(nativeOwner);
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

	// WPF places the window when it creates it, after the window became visible and before it is shown on screen, so the window is placed again
	// from here, which leaves no step to see. The size is the final one by then, and a content that changes it while it loads is taken in by
	// the placement that the load makes.
	private void HandleSourceInitialized(object? sender, EventArgs e)
	{
		SourceInitialized -= HandleSourceInitialized;

		if (!_options.ShowTitleBarIcon)
			ModalInterop.HideTitleBarIcon(this);

		FitToScreen();
	}

	// The pass of SourceInitialized placed the window, so this one only corrects a size that the load changed, and it never takes the
	// application down: the dispatcher of a window that is not modal has no caller to receive the exception. Moving the focus into a window
	// activates it, so a window that opens without taking the focus waits with the initial focus until the user activates it.
	private void HandleLoaded(object sender, RoutedEventArgs e)
	{
		try
		{
			FitToScreen();
		}
		catch (InvalidOperationException exception)
		{
			Trace.TraceWarning($"The modal window could not be placed again after it loaded: {exception.Message}");
		}

		if (ShowActivated || IsActive)
			ModalPresenter.FocusInitial(root: this, _content);
		else
			Activated += HandleFirstActivated;
	}

	private void HandleFirstActivated(object? sender, EventArgs e)
	{
		Activated -= HandleFirstActivated;

		ModalPresenter.FocusInitial(root: this, _content);
	}

	// The size follows the content only once the window is shown, because a custom window style would otherwise be measured too early.
	private void HandleFirstVisible(object sender, DependencyPropertyChangedEventArgs e)
	{
		IsVisibleChanged -= HandleFirstVisible;

		SizeToContent = SizeToContent.WidthAndHeight;

		_options.Opened?.Invoke();
	}

	// The window has its final size once the content is measured, so a window that grew past the screen or off its edge comes back onto the
	// monitor, and a window that opens in the center is centered again over the size it has now. WPF centers a window before it has its size,
	// does not center on a native owner, and reads the restored bounds of a maximized owner, so the window centers over the real rectangle of
	// its owner. An owner that is hidden or minimized leaves nothing to center on, and the window takes the screen of the owner then, as WPF
	// does for CenterScreen, or the screen of the cursor when it has no visible owner at all.
	private void FitToScreen()
	{
		UpdateLayout();

		bool isCentered = WindowStartupLocation switch
		{
			WindowStartupLocation.CenterOwner => this.TryCenterOverOwner() || this.TryCenterOnOwnerScreen() || this.TryCenterOnCursorScreen(),
			WindowStartupLocation.CenterScreen => this.TryCenterOnOwnerScreen() || this.TryCenterOnCursorScreen(),
			_ => false,
		};

		if (!isCentered)
			_ = this.FitToScreens(this.GetBounds());
	}
}
