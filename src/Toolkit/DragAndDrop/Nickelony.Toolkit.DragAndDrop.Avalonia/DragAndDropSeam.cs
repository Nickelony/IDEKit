using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using Element = Avalonia.Controls.Control;

namespace Nickelony.Toolkit.DragAndDrop.Avalonia;

/// <summary>
/// Gives the shared drag and drop source its Avalonia calls: the drag of the operating system, the drop events
/// and the preview.
/// </summary>
/// <remarks>
/// <para>
/// The Avalonia drag starts from the pressed event of the pointer and is awaited, and a drop carries typed data formats
/// instead of names. The engine packages declare the same members, so the shared source reads one set of names.
/// </para>
/// <para>
/// This file is the one place of the package that names the Avalonia <c>DragDrop</c> class, whose drag events,
/// <c>AllowDrop</c> and drag call are members of it.
/// </para>
/// </remarks>
internal static class DragAndDropSeam
{
	private const double PreviewOffset = DragPreviewOverlay.Offset;

	private static readonly DataFormat<string> s_descriptorFormat = DataFormat.CreateStringApplicationFormat(DragHub.DescriptorFormatName);

	internal static Task<TransferEffects> StartDragAsync(Element source, object? triggerEvent, SystemDragRequest request)
	{
		if (triggerEvent is null)
			return Task.FromResult(TransferEffects.None);

		// A wrong event would start no drag and say nothing, so the call refuses it.
		if (triggerEvent is not PointerPressedEventArgs pressed)
			throw new ArgumentException("The drag of Avalonia starts from the pressed event of the pointer.", nameof(triggerEvent));

		return StartDragCoreAsync(source, pressed, request);
	}

	private static async Task<TransferEffects> StartDragCoreAsync(Element source, PointerPressedEventArgs pressed, SystemDragRequest request)
	{
		DataTransfer data = new();

		data.Add(DataTransferItem.Create(s_descriptorFormat, request.DescriptorText));
		data.Add(DataTransferItem.CreateText(request.FilePaths.Count > 0 ? string.Join(Environment.NewLine, request.FilePaths) : request.Label));

		if (TopLevel.GetTopLevel(source)?.StorageProvider is { } storage)
		{
			foreach (string path in request.FilePaths)
			{
				IStorageItem? item = Directory.Exists(path)
					? await storage.TryGetFolderFromPathAsync(path).ConfigureAwait(true)
					: await storage.TryGetFileFromPathAsync(new Uri(path)).ConfigureAwait(true);

				if (item is not null)
					data.Add(DataTransferItem.CreateFile(item));
			}
		}

		DragDropEffects result = await DragDrop.DoDragDropAsync(pressed, data, ToDragDropEffects(request.AllowedEffects)).ConfigureAwait(true);
		return ToTransferEffects(result);
	}

	internal static IDisposable AttachDropTarget(
		Element target,
		Func<DropInput, TransferEffects> dragOver,
		Action dragLeave,
		Func<DropInput, TransferEffects> drop
	)
	{
		bool allowedBefore = DragDrop.GetAllowDrop(target);

		void HandleEnterOrOver(object? sender, DragEventArgs e) => HandleDragOver(e, target, dragOver);
		void HandleLeave(object? sender, DragEventArgs e) => dragLeave();

		void HandleDrop(object? sender, DragEventArgs e)
		{
			e.DragEffects = ToDragDropEffects(drop(ReadDrop(e, target)));
			e.Handled = true;
		}

		DragDrop.SetAllowDrop(target, true);

		DragDrop.AddDragEnterHandler(target, HandleEnterOrOver);
		DragDrop.AddDragOverHandler(target, HandleEnterOrOver);
		DragDrop.AddDragLeaveHandler(target, HandleLeave);
		DragDrop.AddDropHandler(target, HandleDrop);

		return new Subscription(() =>
		{
			DragDrop.RemoveDragEnterHandler(target, HandleEnterOrOver);
			DragDrop.RemoveDragOverHandler(target, HandleEnterOrOver);
			DragDrop.RemoveDragLeaveHandler(target, HandleLeave);
			DragDrop.RemoveDropHandler(target, HandleDrop);
			DragDrop.SetAllowDrop(target, allowedBefore);
		});
	}

	// Native Wayland lets an application place no window and tell no pointer outside its own surfaces, so the preview is a layer in the window.
	internal static object CreatePreview(Element owner, DragPreviewModel model, IDataTemplate? contentTemplate)
	{
		string? platform = TopLevel.GetTopLevel(owner)?.PlatformImpl?.GetType().Namespace;

		return CreatePreview(owner, model, contentTemplate, isOverlayNeeded: DragPreviewOverlay.IsNeededFor(platform));
	}

	// A separate window sits outside the tree of the source, so an override on an ancestor of the source would not reach it,
	// and neither would a theme variant that a scope above the source sets. The preview takes each key's value from the
	// source once, in the variant of the source, and the template still refers to the keys.
	internal static object CreatePreview(Element owner, DragPreviewModel model, IDataTemplate? contentTemplate, bool isOverlayNeeded)
	{
		ThemeVariant variant = owner.ActualThemeVariant;
		DragPreview preview = new() { Content = model };

		if (contentTemplate is not null)
			preview.ContentTemplate = contentTemplate;

		foreach (string key in DragAndDropResourceKeys.PreviewKeys)
		{
			if (owner.TryFindResource(key, variant, out object? value) && value is not null)
				preview.Resources[key] = value;
		}

		if (isOverlayNeeded && DragPreviewOverlay.Open(owner, preview) is { } overlay)
			return overlay;

		Window window = new()
		{
			RequestedThemeVariant = variant,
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
			Content = preview,
			WindowStartupLocation = WindowStartupLocation.Manual,

			// A window takes no font from the source, so it carries it, and the preview inherits it where a style of the preview can still win.
			FontFamily = owner.GetValue(TextElement.FontFamilyProperty),
			FontSize = owner.GetValue(TextElement.FontSizeProperty),
		};

		return window;
	}

	internal static DragPreview? FindPreview(object handle)
	{
		return handle switch
		{
			DragPreviewOverlay overlay => overlay.Preview,
			Window window => window.Content as DragPreview,
			_ => null,
		};
	}

	// The height that the content wants, or the height of the window when that is larger, because a hint below the preview must not lie under
	// the part of the window that the system keeps beyond the content. The bounds of a preview that the window has not sized yet are the
	// size of the window and not of the content, so the measured size answers until the window is shown.
	internal static double GetPreviewHeight(object handle)
	{
		double wanted = FindPreview(handle)?.DesiredSize.Height ?? 0.0;

		return handle is Window { IsVisible: true } window ? Math.Max(wanted, window.ClientSize.Height) : wanted;
	}

	// The window of the preview can leave the window of the source, so the position of the pointer on the screen places it where the system
	// tells that position. The overlay stays inside the window of the source, so it follows only what that window saw.
	internal static bool TryReadPointer(object handle, out double screenX, out double screenY)
	{
		screenX = 0.0;
		screenY = 0.0;

		return handle is Window && CursorInterop.TryGetPosition(out screenX, out screenY);
	}

	// The window opens at its first position, because a window shown before it has one flashes at the corner of the screen.
	internal static void MovePreview(object handle, double screenX, double screenY)
	{
		if (handle is DragPreviewOverlay overlay)
		{
			overlay.Move(screenX, screenY);
			return;
		}

		var window = (Window)handle;

		window.Position = new PixelPoint((int)(screenX + PreviewOffset), (int)(screenY + PreviewOffset));

		if (window.IsVisible)
			return;

		window.Show();

		// On Windows the window is never smaller than the minimum tracking size of the system unless it is a pop-up window.
		PreviewWindowInterop.FitToContent(window);
	}

	internal static void ClosePreview(object handle)
	{
		if (handle is DragPreviewOverlay overlay)
			overlay.Close();
		else
			((Window)handle).Close();
	}

	// Avalonia reports the pointer of a drag only to the controls that accept a drop, so the preview follows the positions that the window
	// of its source sees while the drag passes over it.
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

	internal static IDisposable StartTimer(TimeSpan interval, Action tick)
	{
		DispatcherTimer timer = new() { Interval = interval };

		timer.Tick += (_, _) => tick();
		timer.Start();

		return new TimerHandle(timer);
	}

	private static void HandleDragOver(DragEventArgs e, Element target, Func<DropInput, TransferEffects> over)
	{
		e.DragEffects = ToDragDropEffects(over(ReadDrop(e, target)));
		e.Handled = true;
	}

	private static DropInput ReadDrop(DragEventArgs e, Element target)
	{
		Point position = e.GetPosition(target);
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

		return new DropInput(
			DescriptorText: descriptor,
			files,
			text,
			X: position.X,
			Y: position.Y,
			Modifiers: ItemsControlSeam.ReadModifiers(e.KeyModifiers, OperatingSystem.IsMacOS()),
			AllowedEffects: ToTransferEffects(e.DragEffects)
		);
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
