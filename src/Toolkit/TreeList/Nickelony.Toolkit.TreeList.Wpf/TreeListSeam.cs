using System.Collections.Specialized;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Element = System.Windows.FrameworkElement;
using WpfBrush = System.Windows.Media.Brush;

namespace Nickelony.Toolkit.TreeList.Wpf;

/// <summary>
/// Gives the shared tree list view its WPF calls: the input events, the drag of the operating system, the scroll bar, the rename box and the preview.
/// </summary>
/// <remarks>
/// The WPF drag is a modal loop that returns the final effect, and the list reads the data object of a drop directly. The two toolkit packages
/// declare the same members, so the shared view reads one set of names.
/// </remarks>
internal static class TreeListSeam
{
	private const double PreviewOffset = 16.0;
	private const string PreferredDropEffectFormat = "Preferred DropEffect";

	internal static void SetToolTip(Element element, string? text) => element.ToolTip = text;

	internal static void SetItalic(TextBlock block, bool italic) => block.FontStyle = italic ? FontStyles.Italic : FontStyles.Normal;

	internal static double GetWidth(Element element) => element.ActualWidth;

	internal static double GetHeight(Element element) => element.ActualHeight;

	internal static void SetVisible(Element element, bool isVisible) => element.Visibility = isVisible ? Visibility.Visible : Visibility.Collapsed;

	internal static void SetZIndex(Element element, int zIndex) => Panel.SetZIndex(element, zIndex);

	internal static void SetFocusable(Element element)
	{
		element.Focusable = true;
		element.FocusVisualStyle = null;
	}

	internal static void SetAccessibleName(Element element, string name) => AutomationProperties.SetName(element, name);

	// A client of the automation tree keeps the children of the list and of the rows it read, which the rows that appear, vanish or change
	// their place in the nesting make stale.
	internal static void InvalidateAutomationChildren(Element element)
	{
		if (UIElementAutomationPeer.FromElement(element) is { } peer)
		{
			peer.ResetChildrenCache();
			peer.InvalidatePeer();
		}
	}

	internal static void FocusElement(Element element) => _ = element.Focus();

	// A command that opens the box can come from a menu, whose closing gives the focus back to the list after the command ran.
	internal static void FocusElementLater(Element element, Func<bool> stillWanted)
	{
		_ = element.Dispatcher.BeginInvoke(
			DispatcherPriority.Background,

			() =>
			{
				if (stillWanted() && !element.IsKeyboardFocusWithin)
					_ = element.Focus();
			}
		);
	}

	internal static void AttachFocus(Element element, Action<bool> changed) =>
		element.IsKeyboardFocusWithinChanged += (_, e) => changed((bool)e.NewValue);

	internal static void AttachSizeChanged(Element element, Action changed) => element.SizeChanged += (_, _) => changed();

	internal static (double X, double Y) GetDragThreshold() =>
		(SystemParameters.MinimumHorizontalDragDistance, SystemParameters.MinimumVerticalDragDistance);

	// WPF runs on Windows only, where the cursor interop reads the position during a drag, so no event has to be followed.
	internal static IDisposable TrackPointer(Element owner, Action<double, double> moved) => new Subscription();

	internal static void CapturePointer(Element element, object? source) => _ = element.CaptureMouse();

	internal static void ReleasePointer(Element element, object? source)
	{
		if (element.IsMouseCaptured)
			element.ReleaseMouseCapture();
	}

	internal static ScrollBar CreateScrollBar(Action<double> valueChanged)
	{
		ScrollBar bar = new() { Orientation = Orientation.Vertical, Minimum = 0.0 };

		bar.ValueChanged += (_, e) => valueChanged(e.NewValue);
		return bar;
	}

	internal static void SetScrollBar(ScrollBar bar, double maximum, double viewport, double value)
	{
		bar.Maximum = maximum;
		bar.ViewportSize = viewport;
		bar.LargeChange = Math.Max(viewport, 1.0);
		bar.SmallChange = 22.0;
		bar.Value = value;
	}

	internal static TextBox CreateEditBox()
	{
		return new()
		{
			Padding = new Thickness(left: 2.0, top: 0.0, right: 2.0, bottom: 0.0),
			VerticalContentAlignment = VerticalAlignment.Center,
			BorderThickness = new Thickness(1.0),
		};
	}

	internal static void SelectRange(TextBox box, int start, int length) => box.Select(start, length);

	// A key that an input method editor processed arrives as Key.ImeProcessed, so it maps to none here and the editor keeps it. The composition
	// text is part of the text of the box while the user composes, so a composition event tells the view to hold the text back until it ends.
	internal static void AttachEditBox(
		TextBox box,
		Action<string> changed,
		Func<TreeListEditBoxKind, bool> key,
		Action lostFocus,
		Action<bool> compositionChanged
	)
	{
		box.TextChanged += (_, _) => changed(box.Text);
		box.LostKeyboardFocus += (_, _) => lostFocus();

		TextCompositionManager.AddPreviewTextInputStartHandler(box, (_, e) => compositionChanged(IsComposing(e)));
		TextCompositionManager.AddPreviewTextInputUpdateHandler(box, (_, e) => compositionChanged(IsComposing(e)));

		// The finished text reaches the box before this bubbling event does, even though the box marks the event handled.
		box.AddHandler(TextCompositionManager.TextInputEvent, new TextCompositionEventHandler((_, _) => compositionChanged(false)), handledEventsToo: true);

		box.PreviewKeyDown += (_, e) =>
		{
			TreeListEditBoxKind? mapped = e.Key switch
			{
				Key.Enter => TreeListEditBoxKind.Enter,
				Key.Escape => TreeListEditBoxKind.Escape,
				Key.F2 => TreeListEditBoxKind.CycleSelection,
				_ => null,
			};

			if (mapped is { } value && key(value))
				e.Handled = true;
		};
	}

	private static bool IsComposing(TextCompositionEventArgs e) => !string.IsNullOrEmpty(e.TextComposition.CompositionText);

	// The clipboard of WPF needs the thread of its dispatcher, and a paste of cut files empties it from a pool thread.
	internal static Task InvokeAsync(Element owner, Func<Task> work) =>
		owner.Dispatcher.CheckAccess() ? work() : owner.Dispatcher.InvokeAsync(work).Task.Unwrap();

	internal static Task<T> InvokeAsync<T>(Element owner, Func<Task<T>> work) =>
		owner.Dispatcher.CheckAccess() ? work() : owner.Dispatcher.InvokeAsync(work).Task.Unwrap();

	internal static Task SetClipboardFilesAsync(Element owner, IReadOnlyList<string> paths, bool isCut)
	{
		DataObject data = new();

		data.SetFileDropList([.. paths]);
		data.SetData(PreferredDropEffectFormat, new MemoryStream(ClipboardDropEffects.ToBytes(isCut)));

		try
		{
			Clipboard.SetDataObject(data, copy: true);
		}
		catch (ExternalException exception)
		{
			throw new IOException("The clipboard is in use by another application.", exception);
		}

		return Task.CompletedTask;
	}

	internal static Task<FileClipboardSnapshot?> GetClipboardFilesAsync(Element owner)
	{
		try
		{
			if (!Clipboard.ContainsFileDropList())
				return Task.FromResult<FileClipboardSnapshot?>(null);

			string[] paths = [.. Clipboard.GetFileDropList().Cast<string>()];
			bool isCut = Clipboard.GetData(PreferredDropEffectFormat) is MemoryStream effect && ClipboardDropEffects.IsCut(effect.ToArray());

			return Task.FromResult<FileClipboardSnapshot?>(paths.Length == 0 ? null : new FileClipboardSnapshot(paths, isCut));
		}
		catch (ExternalException exception)
		{
			throw new IOException("The clipboard is in use by another application.", exception);
		}
	}

	internal static Task ClearClipboardAsync(Element owner)
	{
		try
		{
			Clipboard.Clear();
		}
		catch (ExternalException exception)
		{
			throw new IOException("The clipboard is in use by another application.", exception);
		}

		return Task.CompletedTask;
	}

	internal static IDisposable StartTimer(TimeSpan interval, Action tick)
	{
		DispatcherTimer timer = new(DispatcherPriority.Input) { Interval = interval };

		timer.Tick += (_, _) => tick();
		timer.Start();

		return new TimerHandle(timer);
	}

	internal static void AttachInput(Element view, Element surface, TreeListInputHooks hooks)
	{
		surface.MouseDown += (_, e) => hooks.Pressed(ReadPointer(e, surface, isPrimary: e.ChangedButton == MouseButton.Left, clickCount: e.ClickCount));
		surface.MouseMove += (_, e) => hooks.Moved(ReadPointer(e, surface, isPrimary: e.LeftButton == MouseButtonState.Pressed, clickCount: 0));
		surface.MouseUp += (_, e) => hooks.Released(ReadPointer(e, surface, isPrimary: e.ChangedButton == MouseButton.Left, clickCount: 0));
		surface.LostMouseCapture += (_, _) => hooks.CaptureLost();
		surface.MouseWheel += (_, e) => hooks.Wheel(e.Delta > 0 ? -1 : 1);

		view.KeyDown += (_, e) =>
		{
			InputModifiers modifiers = ReadModifiers(Keyboard.Modifiers);

			if (hooks.Key(new TreeListKeyInput(MapKey(e.Key, modifiers), Text: null, modifiers)))
				e.Handled = true;
		};

		view.TextInput += (_, e) =>
		{
			if (!string.IsNullOrEmpty(e.Text) && !char.IsControl(e.Text[0]) && hooks.Key(new TreeListKeyInput(Key: null, e.Text, ReadModifiers(Keyboard.Modifiers))))
				e.Handled = true;
		};

		surface.AllowDrop = true;

		surface.DragEnter += (_, e) => HandleDragOver(e, surface, hooks);
		surface.DragOver += (_, e) => HandleDragOver(e, surface, hooks);
		surface.DragLeave += (_, _) => hooks.DragLeave();

		surface.Drop += (_, e) =>
		{
			e.Effects = ToDragDropEffects(hooks.Drop(ReadDrop(e, surface)));
			e.Handled = true;
		};
	}

	internal static Task<TransferEffects> StartDragAsync(Element source, object? pressSource, TreeListDragRequest request)
	{
		DataObject data = new();

		data.SetData(TreeListDragHub.DescriptorFormatName, request.DescriptorText);

		if (request.FilePaths.Count > 0)
		{
			StringCollection files = [.. request.FilePaths];
			data.SetFileDropList(files);
		}

		data.SetText(request.FilePaths.Count > 0 ? string.Join(Environment.NewLine, request.FilePaths) : request.Label);

		DragDropEffects result = DragDrop.DoDragDrop(source, data, ToDragDropEffects(request.AllowedEffects));
		return Task.FromResult(ToTransferEffects(result));
	}

	internal static object CreatePreview(Element owner, string text, WpfBrush background, WpfBrush foreground)
	{
		Border frame = new()
		{
			Background = background,
			CornerRadius = new CornerRadius(3.0),
			Padding = new Thickness(left: 8.0, top: 3.0, right: 8.0, bottom: 3.0),
			Child = new TextBlock { Text = text, Foreground = foreground },
		};

		Window window = new()
		{
			WindowStyle = WindowStyle.None,
			AllowsTransparency = true,
			Background = Brushes.Transparent,
			ShowInTaskbar = false,
			ShowActivated = false,
			Topmost = true,
			ResizeMode = ResizeMode.NoResize,
			SizeToContent = SizeToContent.WidthAndHeight,
			IsHitTestVisible = false,
			Focusable = false,
			Content = frame,
			WindowStartupLocation = WindowStartupLocation.Manual,
		};

		PreviewWindowInterop.MakeClickThrough(new WindowInteropHelper(window).EnsureHandle());
		return window;
	}

	// The window of the preview can leave the window of the list, so the cursor position of the system places it.
	internal static bool TryReadPointer(object handle, out double screenX, out double screenY) =>
		TreeListCursorInterop.TryGetPosition(out screenX, out screenY);

	// The window opens at its first position, invisible until it stands there, because a window shown before it has one flashes at the corner of
	// the screen.
	internal static void MovePreview(object handle, double screenX, double screenY)
	{
		Window window = (Window)handle;
		IntPtr native = new WindowInteropHelper(window).Handle;

		int x = (int)(screenX + PreviewOffset);
		int y = (int)(screenY + PreviewOffset);

		PreviewWindowInterop.MoveTo(native, x, y);

		if (window.IsVisible)
			return;

		window.Opacity = 0.0;
		window.Show();

		PreviewWindowInterop.MoveTo(native, x, y);
		window.Opacity = 1.0;
	}

	internal static void ClosePreview(object handle) => ((Window)handle).Close();

	private static void HandleDragOver(DragEventArgs e, Element surface, TreeListInputHooks hooks)
	{
		e.Effects = ToDragDropEffects(hooks.DragOver(ReadDrop(e, surface)));
		e.Handled = true;
	}

	private static TreeListDropInput ReadDrop(DragEventArgs e, Element surface)
	{
		Point position = e.GetPosition(surface);
		IDataObject data = e.Data;
		string? descriptor = data.GetDataPresent(TreeListDragHub.DescriptorFormatName) ? data.GetData(TreeListDragHub.DescriptorFormatName) as string : null;
		string[] files = data.GetDataPresent(DataFormats.FileDrop) && data.GetData(DataFormats.FileDrop) is string[] dropped ? dropped : [];
		string? text = data.GetDataPresent(DataFormats.UnicodeText) ? data.GetData(DataFormats.UnicodeText) as string : null;

		return new TreeListDropInput(DescriptorText: descriptor, files, text, X: position.X, Y: position.Y, Modifiers: ReadModifiers(e.KeyStates), AllowedEffects: ToTransferEffects(e.AllowedEffects));
	}

	private static TreeListPointerInput ReadPointer(MouseEventArgs e, Element surface, bool isPrimary, int clickCount)
	{
		Point position = e.GetPosition(surface);
		return new TreeListPointerInput(X: position.X, Y: position.Y, Modifiers: ReadModifiers(Keyboard.Modifiers), isPrimary, clickCount, Source: e);
	}

	private static InputModifiers ReadModifiers(ModifierKeys keys)
	{
		InputModifiers modifiers = InputModifiers.None;

		if (keys.HasFlag(ModifierKeys.Control))
			modifiers |= InputModifiers.Control;

		if (keys.HasFlag(ModifierKeys.Shift))
			modifiers |= InputModifiers.Shift;

		if (keys.HasFlag(ModifierKeys.Alt))
			modifiers |= InputModifiers.Alt;

		if (keys.HasFlag(ModifierKeys.Windows))
			modifiers |= InputModifiers.Meta;

		return modifiers;
	}

	private static InputModifiers ReadModifiers(DragDropKeyStates states)
	{
		InputModifiers modifiers = InputModifiers.None;

		if (states.HasFlag(DragDropKeyStates.ControlKey))
			modifiers |= InputModifiers.Control;

		if (states.HasFlag(DragDropKeyStates.ShiftKey))
			modifiers |= InputModifiers.Shift;

		if (states.HasFlag(DragDropKeyStates.AltKey))
			modifiers |= InputModifiers.Alt;

		return modifiers;
	}

	internal static TreeListKeyKind? MapKey(Key key, InputModifiers modifiers)
	{
		return key switch
		{
			Key.Up => TreeListKeyKind.Up,
			Key.Down => TreeListKeyKind.Down,
			Key.PageUp => TreeListKeyKind.PageUp,
			Key.PageDown => TreeListKeyKind.PageDown,
			Key.Home => TreeListKeyKind.Home,
			Key.End => TreeListKeyKind.End,
			Key.Left => TreeListKeyKind.Left,
			Key.Right => TreeListKeyKind.Right,
			Key.Space => TreeListKeyKind.Space,
			Key.Enter => TreeListKeyKind.Enter,
			Key.F2 => TreeListKeyKind.Rename,
			Key.Delete => TreeListKeyKind.Delete,
			Key.Multiply => TreeListKeyKind.ExpandSubtree,
			Key.Escape => TreeListKeyKind.Escape,
			Key.A when modifiers.HasFlag(InputModifiers.Control) => TreeListKeyKind.SelectAll,
			Key.X when IsCommandChord(modifiers) => TreeListKeyKind.Cut,
			Key.C when IsCommandChord(modifiers) => TreeListKeyKind.Copy,
			Key.V when IsCommandChord(modifiers) => TreeListKeyKind.Paste,
			Key.F when IsCommandChord(modifiers) => TreeListKeyKind.Filter,
			_ => null,
		};
	}

	// Control with the letter alone: Shift or Alt makes the stroke another shortcut of the application.
	private static bool IsCommandChord(InputModifiers modifiers) =>
		modifiers.HasFlag(InputModifiers.Control) && !modifiers.HasFlag(InputModifiers.Shift) && !modifiers.HasFlag(InputModifiers.Alt);

	private static DragDropEffects ToDragDropEffects(TransferEffects effects)
	{
		DragDropEffects result = DragDropEffects.None;

		if (effects.HasFlag(TransferEffects.Move))
			result |= DragDropEffects.Move;

		if (effects.HasFlag(TransferEffects.Copy))
			result |= DragDropEffects.Copy;

		if (effects.HasFlag(TransferEffects.Link))
			result |= DragDropEffects.Link;

		return result;
	}

	private static TransferEffects ToTransferEffects(DragDropEffects effects)
	{
		TransferEffects result = TransferEffects.None;

		if (effects.HasFlag(DragDropEffects.Move))
			result |= TransferEffects.Move;

		if (effects.HasFlag(DragDropEffects.Copy))
			result |= TransferEffects.Copy;

		if (effects.HasFlag(DragDropEffects.Link))
			result |= TransferEffects.Link;

		return result;
	}

	private sealed class TimerHandle(DispatcherTimer timer) : IDisposable
	{
		public void Dispose() => timer.Stop();
	}

	private sealed class Subscription : IDisposable
	{
		public void Dispose() { }
	}
}
