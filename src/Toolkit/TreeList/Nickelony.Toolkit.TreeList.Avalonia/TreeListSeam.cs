using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Element = Avalonia.Controls.Control;
using AvaloniaBrush = Avalonia.Media.IBrush;

namespace Nickelony.Toolkit.TreeList.Avalonia;

/// <summary>
/// Gives the shared tree list view its Avalonia calls: the input events, the drag of the operating system, the scroll bar, the rename box
/// and the preview.
/// </summary>
/// <remarks>
/// The Avalonia drag starts from the pressed event of the pointer and is awaited, and a drop carries typed data formats instead of names.
/// The two toolkit packages declare the same members, so the shared view reads one set of names.
/// </remarks>
internal static class TreeListSeam
{
	private const double PreviewOffset = 16.0;
	private const double DragThreshold = 4.0;

	private static readonly DataFormat<string> s_descriptorFormat = DataFormat.CreateStringApplicationFormat(TreeListDragHub.DescriptorFormatName);

	internal static void SetToolTip(Element element, string? text) => ToolTip.SetTip(element, text);

	internal static void SetItalic(TextBlock block, bool italic) => block.FontStyle = italic ? FontStyle.Italic : FontStyle.Normal;

	internal static double GetWidth(Element element) => element.Bounds.Width;

	internal static double GetHeight(Element element) => element.Bounds.Height;

	internal static void SetVisible(Element element, bool isVisible) => element.IsVisible = isVisible;

	internal static void SetZIndex(Element element, int zIndex) => element.ZIndex = zIndex;

	internal static void SetFocusable(Element element) => element.Focusable = true;

	internal static void SetAccessibleName(Element element, string name) => AutomationProperties.SetName(element, name);

	internal static void FocusElement(Element element) => _ = element.Focus();

	// A command that opens the box can come from a menu, whose closing gives the focus back to the list after the command ran.
	internal static void FocusElementLater(Element element, Func<bool> stillWanted)
	{
		Dispatcher.UIThread.Post(
			() =>
			{
				if (stillWanted() && !element.IsKeyboardFocusWithin)
					_ = element.Focus();
			},

			DispatcherPriority.Background
		);
	}

	internal static void AttachFocus(Element element, Action<bool> changed)
	{
		element.GotFocus += (_, _) => changed(true);
		element.LostFocus += (_, _) => changed(element.IsKeyboardFocusWithin);
	}

	internal static void AttachSizeChanged(Element element, Action changed) => element.SizeChanged += (_, _) => changed();

	internal static (double X, double Y) GetDragThreshold() => (DragThreshold, DragThreshold);

	// Avalonia reports the pointer of a drag only to the controls that accept a drop, so the preview follows the positions that the window
	// of its list sees while the drag passes over it.
	internal static IDisposable TrackPointer(Element owner, Action<double, double> moved)
	{
		if (TopLevel.GetTopLevel(owner) is not { } top)
			return new Subscription(() => { });

		void Handle(object? sender, DragEventArgs e)
		{
			PixelPoint onScreen = top.PointToScreen(e.GetPosition(top));
			moved(onScreen.X, onScreen.Y);
		}

		top.AddHandler(DragDrop.DragOverEvent, Handle, handledEventsToo: true);
		return new Subscription(() => top.RemoveHandler(DragDrop.DragOverEvent, Handle));
	}

	internal static void CapturePointer(Element element, object? source)
	{
		if (source is PointerEventArgs args)
			args.Pointer.Capture(element);
	}

	internal static void ReleasePointer(Element element, object? source)
	{
		if (source is PointerEventArgs args && args.Pointer.Captured == element)
			args.Pointer.Capture(null);
	}

	internal static ScrollBar CreateScrollBar(Action<double> valueChanged)
	{
		ScrollBar bar = new()
		{
			Orientation = Orientation.Vertical,
			Minimum = 0.0,
			Visibility = ScrollBarVisibility.Visible,
			AllowAutoHide = false,
		};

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
			MinHeight = 0.0,
			VerticalContentAlignment = VerticalAlignment.Center,
			BorderThickness = new Thickness(1.0),
		};
	}

	internal static void SelectRange(TextBox box, int start, int length)
	{
		box.SelectionStart = start;
		box.SelectionEnd = start + length;
	}

	internal static void AttachEditBox(TextBox box, Action<string> changed, Action<TreeListEditBoxKind> key, Action lostFocus)
	{
		box.TextChanged += (_, _) => changed(box.Text ?? string.Empty);
		box.LostFocus += (_, _) => lostFocus();

		box.AddHandler(
			InputElement.KeyDownEvent,

			(object? _, KeyEventArgs e) =>
			{
				TreeListEditBoxKind? mapped = e.Key switch
				{
					Key.Enter => TreeListEditBoxKind.Enter,
					Key.Escape => TreeListEditBoxKind.Escape,
					Key.F2 => TreeListEditBoxKind.CycleSelection,
					_ => null,
				};

				if (mapped is { } value)
				{
					e.Handled = true;
					key(value);
				}
			},

			global::Avalonia.Interactivity.RoutingStrategies.Tunnel
		);
	}

	internal static IDisposable StartTimer(TimeSpan interval, Action tick)
	{
		DispatcherTimer timer = new() { Interval = interval };

		timer.Tick += (_, _) => tick();
		timer.Start();

		return new TimerHandle(timer);
	}

	internal static void AttachInput(Element view, Element surface, TreeListInputHooks hooks)
	{
		surface.PointerPressed += (_, e) => hooks.Pressed(ReadPointer(e, surface, isPrimary: e.GetCurrentPoint(surface).Properties.IsLeftButtonPressed, clickCount: e.ClickCount));
		surface.PointerMoved += (_, e) => hooks.Moved(ReadPointer(e, surface, isPrimary: e.GetCurrentPoint(surface).Properties.IsLeftButtonPressed, clickCount: 0));
		surface.PointerReleased += (_, e) => hooks.Released(ReadPointer(e, surface, isPrimary: e.InitialPressMouseButton == MouseButton.Left, clickCount: 0));
		surface.PointerCaptureLost += (_, _) => hooks.CaptureLost();
		surface.PointerWheelChanged += (_, e) => hooks.Wheel(e.Delta.Y > 0.0 ? -1 : 1);

		view.KeyDown += (_, e) =>
		{
			InputModifiers modifiers = ReadModifiers(e.KeyModifiers);

			if (hooks.Key(new TreeListKeyInput(MapKey(e.Key, modifiers), Text: null, modifiers)))
				e.Handled = true;
		};

		view.TextInput += (_, e) =>
		{
			if (!string.IsNullOrEmpty(e.Text) && !char.IsControl(e.Text[0]) && hooks.Key(new TreeListKeyInput(Key: null, e.Text, InputModifiers.None)))
				e.Handled = true;
		};

		DragDrop.SetAllowDrop(surface, true);
		DragDrop.AddDragEnterHandler(surface, (_, e) => HandleDragOver(e, surface, hooks));
		DragDrop.AddDragOverHandler(surface, (_, e) => HandleDragOver(e, surface, hooks));
		DragDrop.AddDragLeaveHandler(surface, (_, _) => hooks.DragLeave());

		DragDrop.AddDropHandler(
			surface,

			(_, e) =>
			{
				e.DragEffects = ToDragDropEffects(hooks.Drop(ReadDrop(e, surface)));
				e.Handled = true;
			}
		);
	}

	internal static async Task<TransferEffects> StartDragAsync(Element source, object? pressSource, TreeListDragRequest request)
	{
		if (pressSource is not PointerPressedEventArgs pressed)
			return TransferEffects.None;

		DataTransfer data = new();

		data.Add(DataTransferItem.Create(s_descriptorFormat, request.DescriptorText));
		data.Add(DataTransferItem.CreateText(request.FilePaths.Count > 0 ? string.Join(Environment.NewLine, request.FilePaths) : request.Label));

		if (TopLevel.GetTopLevel(source)?.StorageProvider is { } storage)
		{
			foreach (string path in request.FilePaths)
			{
				IStorageItem? item = Directory.Exists(path) ? await storage.TryGetFolderFromPathAsync(path).ConfigureAwait(true) : await storage.TryGetFileFromPathAsync(new Uri(path)).ConfigureAwait(true);

				if (item is not null)
					data.Add(DataTransferItem.CreateFile(item));
			}
		}

		DragDropEffects result = await DragDrop.DoDragDropAsync(pressed, data, ToDragDropEffects(request.AllowedEffects)).ConfigureAwait(true);
		return ToTransferEffects(result);
	}

	internal static object CreatePreview(Element owner, string text, AvaloniaBrush background, AvaloniaBrush foreground)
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
			WindowDecorations = WindowDecorations.None,
			ShowInTaskbar = false,
			ShowActivated = false,
			Topmost = true,
			CanResize = false,
			SizeToContent = SizeToContent.WidthAndHeight,
			Background = Brushes.Transparent,
			TransparencyLevelHint = [WindowTransparencyLevel.Transparent],
			IsHitTestVisible = false,
			Focusable = false,
			Content = frame,
			WindowStartupLocation = WindowStartupLocation.Manual,
		};

		return window;
	}

	// The window opens at its first position, because a window shown before it has one flashes at the corner of the screen.
	internal static void MovePreview(object handle, double screenX, double screenY)
	{
		Window window = (Window)handle;

		window.Position = new PixelPoint((int)(screenX + PreviewOffset), (int)(screenY + PreviewOffset));

		if (!window.IsVisible)
			window.Show();
	}

	internal static void ClosePreview(object handle) => ((Window)handle).Close();

	private static void HandleDragOver(DragEventArgs e, Element surface, TreeListInputHooks hooks)
	{
		e.DragEffects = ToDragDropEffects(hooks.DragOver(ReadDrop(e, surface)));
		e.Handled = true;
	}

	private static TreeListDropInput ReadDrop(DragEventArgs e, Element surface)
	{
		Point position = e.GetPosition(surface);
		IDataTransfer data = e.DataTransfer;

		string? descriptor = data.TryGetValue(s_descriptorFormat);
		string? text = data.TryGetText();

		List<string> files = [];

		if (data.TryGetFiles() is { } items)
		{
			foreach (IStorageItem item in items)
			{
				if (item.TryGetLocalPath() is { } path)
					files.Add(path);
			}
		}

		return new TreeListDropInput(DescriptorText: descriptor, files, text, X: position.X, Y: position.Y, Modifiers: ReadModifiers(e.KeyModifiers), AllowedEffects: ToTransferEffects(e.DragEffects));
	}

	private static TreeListPointerInput ReadPointer(PointerEventArgs e, Element surface, bool isPrimary, int clickCount)
	{
		Point position = e.GetPosition(surface);
		return new TreeListPointerInput(X: position.X, Y: position.Y, Modifiers: ReadModifiers(e.KeyModifiers), isPrimary, clickCount, Source: e);
	}

	private static InputModifiers ReadModifiers(KeyModifiers keys)
	{
		InputModifiers modifiers = InputModifiers.None;

		if (keys.HasFlag(KeyModifiers.Control))
			modifiers |= InputModifiers.Control;

		if (keys.HasFlag(KeyModifiers.Shift))
			modifiers |= InputModifiers.Shift;

		if (keys.HasFlag(KeyModifiers.Alt))
			modifiers |= InputModifiers.Alt;

		if (keys.HasFlag(KeyModifiers.Meta))
			modifiers |= InputModifiers.Meta;

		return modifiers;
	}

	private static TreeListKeyKind? MapKey(Key key, InputModifiers modifiers)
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
			_ => null,
		};
	}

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

	private sealed class Subscription(Action detach) : IDisposable
	{
		public void Dispose() => detach();
	}
}
