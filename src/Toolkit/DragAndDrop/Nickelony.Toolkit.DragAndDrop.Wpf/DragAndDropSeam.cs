using System.Collections.Specialized;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Element = System.Windows.FrameworkElement;

namespace Nickelony.Toolkit.DragAndDrop.Wpf;

/// <summary>
/// Gives the shared drag and drop source its WPF calls: the drag of the operating system, the drop events
/// and the preview window.
/// </summary>
/// <remarks>
/// <para>
/// The WPF drag is a modal loop that returns the final effect, and a target reads the data object of a drop directly.
/// The engine packages declare the same members, so the shared source reads one set of names.
/// </para>
/// <para>
/// This file is the one place of the package that names the WPF <c>DragDrop</c> class.
/// </para>
/// </remarks>
internal static class DragAndDropSeam
{
	private const double PreviewOffset = 16.0;

	internal static Task<TransferEffects> StartDragAsync(Element source, object? triggerEvent, SystemDragRequest request)
	{
		DataObject data = new();

		data.SetData(DragHub.DescriptorFormatName, request.DescriptorText);

		if (request.FilePaths.Count > 0)
		{
			StringCollection files = [.. request.FilePaths];
			data.SetFileDropList(files);
		}

		data.SetText(request.FilePaths.Count > 0 ? string.Join(Environment.NewLine, request.FilePaths) : request.Label);

		DragDropEffects result = DragDrop.DoDragDrop(source, data, ToDragDropEffects(request.AllowedEffects));
		return Task.FromResult(ToTransferEffects(result));
	}

	internal static IDisposable AttachDropTarget(
		Element target,
		Func<DropInput, TransferEffects> dragOver,
		Action dragLeave,
		Func<DropInput, TransferEffects> drop
	)
	{
		bool allowedBefore = target.AllowDrop;

		void HandleEnterOrOver(object sender, DragEventArgs e) => HandleDragOver(e, target, dragOver);
		void HandleLeave(object sender, DragEventArgs e) => dragLeave();

		void HandleDrop(object sender, DragEventArgs e)
		{
			e.Effects = ToDragDropEffects(drop(ReadDrop(e, target)));
			e.Handled = true;
		}

		target.AllowDrop = true;

		target.DragEnter += HandleEnterOrOver;
		target.DragOver += HandleEnterOrOver;
		target.DragLeave += HandleLeave;
		target.Drop += HandleDrop;

		return new Subscription(() =>
		{
			target.DragEnter -= HandleEnterOrOver;
			target.DragOver -= HandleEnterOrOver;
			target.DragLeave -= HandleLeave;
			target.Drop -= HandleDrop;

			target.AllowDrop = allowedBefore;
		});
	}

	// The window sits outside the tree of the source, so an override on an ancestor of the source would not reach it. The preview takes the value of
	// each of its keys from the source once, and the template still refers to the keys. The window takes the font of the source for the same reason:
	// without it the label draws in the system font, and a style of the preview that sets a font still wins over the inherited one.
	internal static object CreatePreview(Element owner, DragPreviewModel model, DataTemplate? contentTemplate)
	{
		DragPreview preview = new() { Content = model };

		if (contentTemplate is not null)
			preview.ContentTemplate = contentTemplate;

		foreach (ComponentResourceKey key in DragAndDropResourceKeys.PreviewKeys)
		{
			if (owner.TryFindResource(key) is { } value)
				preview.Resources[key] = value;
		}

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
			Content = preview,
			WindowStartupLocation = WindowStartupLocation.Manual,
			FontFamily = TextElement.GetFontFamily(owner),
			FontSize = TextElement.GetFontSize(owner),
		};

		IntPtr native = new WindowInteropHelper(window).EnsureHandle();

		PreviewWindowInterop.MakeClickThrough(native);

		// WPF floors the size of a window that sizes to its content at the minimum tracking size that it read while the handle was created, which is
		// the one of the system (136 by 39 pixels at 100 percent) for a window with no position and in a Per-Monitor-V2 thread, however small the
		// content is. A resize after the styles are final makes it read the real minimum. The window is hidden, so nothing flashes.
		PreviewWindowInterop.RereadMinimumSize(native);

		return window;
	}

	internal static DragPreview? FindPreview(object handle) => (handle as Window)?.Content as DragPreview;

	internal static double GetPreviewHeight(object handle) => FindPreview(handle)?.ActualHeight ?? 0.0;

	// The window of the preview can leave the window of the source, so the cursor position of the system places it.
	internal static bool TryReadPointer(object handle, out double screenX, out double screenY) =>
		CursorInterop.TryGetPosition(out screenX, out screenY);

	// The window opens at its first position, invisible until it stands there, because a window shown before it has one flashes at the corner of
	// the screen.
	internal static void MovePreview(object handle, double screenX, double screenY)
	{
		var window = (Window)handle;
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

	// WPF runs on Windows only, where the cursor interop reads the position during a drag, so no event has to be followed.
	internal static IDisposable TrackPointer(Element owner, Action<double, double> moved) => new Subscription(() => { });

	internal static IDisposable StartTimer(TimeSpan interval, Action tick)
	{
		DispatcherTimer timer = new(DispatcherPriority.Input) { Interval = interval };

		timer.Tick += (_, _) => tick();
		timer.Start();

		return new TimerHandle(timer);
	}

	private static void HandleDragOver(DragEventArgs e, Element target, Func<DropInput, TransferEffects> over)
	{
		e.Effects = ToDragDropEffects(over(ReadDrop(e, target)));
		e.Handled = true;
	}

	private static DropInput ReadDrop(DragEventArgs e, Element target)
	{
		Point position = e.GetPosition(target);
		IDataObject data = e.Data;
		string? descriptor = data.GetDataPresent(DragHub.DescriptorFormatName) ? data.GetData(DragHub.DescriptorFormatName) as string : null;
		string[] files = data.GetDataPresent(DataFormats.FileDrop) && data.GetData(DataFormats.FileDrop) is string[] dropped ? dropped : [];
		string? text = data.GetDataPresent(DataFormats.UnicodeText) ? data.GetData(DataFormats.UnicodeText) as string : null;

		return new DropInput(
			DescriptorText: descriptor,
			files,
			text,
			X: position.X,
			Y: position.Y,
			Modifiers: ReadModifiers(e.KeyStates),
			AllowedEffects: ToTransferEffects(e.AllowedEffects)
		);
	}

	private static InputModifiers ReadModifiers(DragDropKeyStates states)
	{
		InputModifiers modifiers = InputModifiers.None;

		if (states.HasFlag(DragDropKeyStates.ControlKey))
			modifiers |= InputModifiers.Primary;

		if (states.HasFlag(DragDropKeyStates.ShiftKey))
			modifiers |= InputModifiers.Shift;

		if (states.HasFlag(DragDropKeyStates.AltKey))
			modifiers |= InputModifiers.Alt;

		return modifiers;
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
