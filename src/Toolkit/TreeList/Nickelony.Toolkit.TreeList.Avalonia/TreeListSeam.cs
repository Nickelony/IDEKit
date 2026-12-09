using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Element = Avalonia.Controls.Control;

namespace Nickelony.Toolkit.TreeList.Avalonia;

/// <summary>
/// Gives the shared tree list view its Avalonia calls: the input events, the scroll bar, the rename box
/// and the clipboard.
/// </summary>
/// <remarks>
/// The drag of the operating system, the reading of a drop and the preview
/// belong to <c>Nickelony.Toolkit.DragAndDrop.Avalonia</c>. The WPF seam declares the same members, so the shared view
/// reads one set of names.
/// </remarks>
internal static class TreeListSeam
{
	private const double DragThreshold = 4.0;

	// Windows file managers tell a cut from a copy with the preferred drop effect, and Linux file managers with their own formats.
	private static readonly DataFormat<byte[]> s_preferredDropEffect = DataFormat.CreateBytesPlatformFormat("Preferred DropEffect");

	private static readonly DataFormat<string> s_gnomeCopiedFiles = DataFormat.CreateStringPlatformFormat("x-special/gnome-copied-files");
	private static readonly DataFormat<string> s_kdeCutSelection = DataFormat.CreateStringPlatformFormat("application/x-kde-cutselection");

	internal static void SetToolTip(Element element, string? text) => ToolTip.SetTip(element, text);

	// Shows a text with the highlighted runs of its matched characters bold, or as plain text when no run is highlighted.
	internal static void SetRuns(TextBlock block, string text, IReadOnlyList<HighlightRun> runs)
	{
		block.Inlines?.Clear();

		if (!runs.Any(run => run.IsHighlighted))
		{
			block.Text = text;
			return;
		}

		block.Text = null;
		block.Inlines ??= [];

		foreach ((string runText, bool isHighlighted) in runs)
			block.Inlines.Add(new Run(runText) { FontWeight = isHighlighted ? FontWeight.Bold : FontWeight.Normal });
	}

	// Makes a text block draw with the foreground of a control, which it would otherwise inherit, so a TextBlock style of the host cannot override it.
	// The subscription keeps the block alive for as long as the control lives, so the caller disposes it when the block leaves.
	internal static IDisposable? BindForeground(TextBlock block, TemplatedControl owner) =>
		block.Bind(TextBlock.ForegroundProperty, owner.GetObservable(TemplatedControl.ForegroundProperty));

	// The font size that a host sets for the triangle that expands a row, which is absent while the triangle takes the font of the list.
	internal static bool TryGetExpanderFontSize(Element owner, out double size)
	{
		bool isFound = owner.TryFindResource(TreeListResourceKeys.TreeListRowElementExpanderFontSize, owner.ActualThemeVariant, out object? found);

		if (isFound && found is double value)
		{
			size = value;
			return true;
		}

		size = 0.0;
		return false;
	}

	// The element turns around the middle of its own bounds, which is where Avalonia puts the origin of a transform unless it is set. Each element
	// has a transform of its own, so a host that changes one of them changes no other row.
	internal static void SetQuarterTurn(Element element, bool isTurned)
	{
		if (!isTurned)
			element.RenderTransform = null;
		else if (element.RenderTransform is not RotateTransform { Angle: 90.0 })
			element.RenderTransform = new RotateTransform(90.0);
	}

	internal static double GetWidth(Element element) => element.Bounds.Width;

	internal static double GetHeight(Element element) => element.Bounds.Height;

	// The height that an element wants for its content, which a place for it depends on before the layout pass that sizes it.
	internal static double MeasureHeight(Element element)
	{
		element.Measure(Size.Infinity);
		return element.DesiredSize.Height;
	}

	internal static void SetVisible(Element element, bool isVisible) => element.IsVisible = isVisible;

	internal static void SetZIndex(Element element, int zIndex) => element.ZIndex = zIndex;

	internal static void SetMargin(Element element, double horizontal, double vertical) =>
		element.Margin = new Thickness(left: horizontal, top: vertical, right: horizontal, bottom: vertical);

	// The left margin of the label part, which keeps the label clear of the icon; the other sides stay as the template has them.
	internal static void SetLeftMargin(Element element, double left)
	{
		Thickness margin = element.Margin;

		element.Margin = new Thickness(left, margin.Top, margin.Right, margin.Bottom);
	}

	internal static void SetFocusable(Element element) => element.Focusable = true;

	internal static void SetAccessibleName(Element element, string name) => AutomationProperties.SetName(element, name);

	// A client of the automation tree keeps the children of the list and of the rows it read, which the rows that appear, vanish or change
	// their place in the nesting make stale.
	internal static void InvalidateAutomationChildren(Element element)
	{
		switch (ControlAutomationPeer.FromElement(element))
		{
			case TreeListViewAutomationPeer list:
				list.RefreshChildren();
				break;

			case TreeListRowAutomationPeer row:
				row.RefreshChildren();
				break;
		}
	}

	internal static void FocusElement(Element element) => _ = element.Focus();

	// A row element that joins a list in a window has its template at once, so the parts exist when the first row binds.
	internal static void ApplyTemplate(Element element) => element.ApplyTemplate();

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

	internal static void AttachScrollBar(ScrollBar bar, Action<double> valueChanged) => bar.ValueChanged += (_, e) => valueChanged(e.NewValue);

	internal static void SetScrollBar(ScrollBar bar, double maximum, double viewport, double value)
	{
		bar.Maximum = maximum;
		bar.ViewportSize = viewport;
		bar.LargeChange = Math.Max(viewport, 1.0);
		bar.SmallChange = 22.0;
		bar.Value = value;
	}

	internal static void SelectRange(TextBox box, int start, int length)
	{
		box.SelectionStart = start;
		box.SelectionEnd = start + length;
	}

	// The distance from the left edge of the box to where its first character draws, which holds the border, the padding and any inset of the
	// template of the host. The box is measured and arranged at the given width and its own height when no layout pass reached it yet, and the
	// horizontal scroll of the text is taken out, so the answer does not depend on how far a long name has scrolled. The result is false while
	// the box has no text presenter to read.
	internal static bool TryGetTextInset(TextBox box, double width, out double inset)
	{
		inset = 0.0;

		if (double.IsNaN(box.Height))
			return false;

		if (!box.IsArrangeValid || box.Bounds.Width <= 0.0)
		{
			box.Measure(new Size(width, box.Height));
			box.Arrange(new Rect(x: 0.0, y: 0.0, width, box.Height));

			// The arrange put the box at the origin, so the canvas arranges it again, whether or not anything else changed.
			(box.GetVisualParent() as Control)?.InvalidateArrange();
		}

		TextPresenter? presenter = box.GetVisualDescendants().OfType<TextPresenter>().FirstOrDefault();

		if (presenter?.TranslatePoint(default, box) is not { } origin)
			return false;

		double scroll = GetScrollOffset(presenter, box);

		inset = origin.X + scroll;
		return true;
	}

	// The horizontal scroll of the text of a box, from the scroll viewer between its presenter and the box, and never
	// from one of the host around the box.
	private static double GetScrollOffset(Visual presenter, Visual box)
	{
		foreach (Visual ancestor in presenter.GetVisualAncestors())
		{
			if (ancestor == box)
				return 0.0;

			if (ancestor is ScrollViewer viewer)
				return viewer.Offset.X;
		}

		return 0.0;
	}

	// The box keeps the unfinished text of an input method editor out of its own text and hands it to the presenter, so the composition is read
	// from the presenter. The view holds the validation back until the composition ends, and the editor keeps the keys it processed.
	internal static void AttachEditBox(
		TextBox box,
		Action<string> changed,
		Func<TreeListEditBoxKind, bool> key,
		Action lostFocus,
		Action<bool> compositionChanged
	)
	{
		box.TextChanged += (_, _) => changed(box.Text ?? string.Empty);
		box.LostFocus += (_, _) => lostFocus();

		TextPresenter? presenter = null;

		void HandlePresenterChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
		{
			if (e.Property == TextPresenter.PreeditTextProperty)
				compositionChanged(!string.IsNullOrEmpty(e.GetNewValue<string?>()));
		}

		box.TemplateApplied += (_, e) =>
		{
			if (presenter is not null)
				presenter.PropertyChanged -= HandlePresenterChanged;

			presenter = e.NameScope.Find<TextPresenter>("PART_TextPresenter") ?? box.GetVisualDescendants().OfType<TextPresenter>().FirstOrDefault();

			if (presenter is not null)
				presenter.PropertyChanged += HandlePresenterChanged;
		};

		box.AddHandler(
			InputElement.KeyDownEvent,

			(_, e) =>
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
			},

			global::Avalonia.Interactivity.RoutingStrategies.Tunnel
		);
	}

	// The clipboard of a window belongs to the thread of the window, and a paste of cut files empties it from a pool thread.
	internal static Task InvokeAsync(Element owner, Func<Task> workAsync) =>
		Dispatcher.UIThread.CheckAccess() ? workAsync() : Dispatcher.UIThread.InvokeAsync(workAsync);

	internal static Task<T> InvokeAsync<T>(Element owner, Func<Task<T>> workAsync) =>
		Dispatcher.UIThread.CheckAccess() ? workAsync() : Dispatcher.UIThread.InvokeAsync(workAsync);

	internal static async Task SetClipboardFilesAsync(Element owner, IReadOnlyList<string> paths, bool isCut)
	{
		if (TopLevel.GetTopLevel(owner) is not { Clipboard: { } clipboard, StorageProvider: { } storage })
			throw new InvalidOperationException("The list is not in a window, so it has no clipboard.");

		DataTransfer data = new();

		foreach (string path in paths)
		{
			IStorageItem? item = Directory.Exists(path)
				? await storage.TryGetFolderFromPathAsync(path).ConfigureAwait(true)
				: await storage.TryGetFileFromPathAsync(new Uri(path)).ConfigureAwait(true);

			if (item is not null)
				data.Add(DataTransferItem.CreateFile(item));
		}

		if (OperatingSystem.IsWindows())
		{
			data.Add(DataTransferItem.Create(s_preferredDropEffect, ClipboardDropEffects.ToBytes(isCut)));
		}
		else if (OperatingSystem.IsLinux())
		{
			data.Add(DataTransferItem.Create(s_gnomeCopiedFiles, CopiedFilesText.Format(paths, isCut)));
			data.Add(DataTransferItem.Create(s_kdeCutSelection, isCut ? "1" : "0"));
		}

		await clipboard.SetDataAsync(data).ConfigureAwait(true);
	}

	internal static async Task<FileClipboardSnapshot?> GetClipboardFilesAsync(Element owner)
	{
		if (TopLevel.GetTopLevel(owner)?.Clipboard is not { } clipboard)
			return null;

		IReadOnlyList<IStorageItem>? items = await clipboard.TryGetFilesAsync().ConfigureAwait(true);

		if (items is null)
			return null;

		List<string> paths = [];

		foreach (IStorageItem item in items)
		{
			if (item.TryGetLocalPath() is { } path)
				paths.Add(path);

			item.Dispose();
		}

		if (paths.Count == 0)
			return null;

		bool isCut = false;

		if (OperatingSystem.IsWindows())
		{
			isCut = await clipboard.TryGetValueAsync(s_preferredDropEffect).ConfigureAwait(true) is { } effect && ClipboardDropEffects.IsCut(effect);
		}
		else if (OperatingSystem.IsLinux())
		{
			isCut =
				(await clipboard.TryGetValueAsync(s_gnomeCopiedFiles).ConfigureAwait(true) is { } gnome && CopiedFilesText.IsCut(gnome))
				|| await clipboard.TryGetValueAsync(s_kdeCutSelection).ConfigureAwait(true) is "1";
		}

		return new FileClipboardSnapshot(paths, isCut);
	}

	internal static async Task ClearClipboardAsync(Element owner)
	{
		if (TopLevel.GetTopLevel(owner)?.Clipboard is { } clipboard)
			await clipboard.ClearAsync().ConfigureAwait(true);
	}

	// The work runs after the input that is already waiting, so the leave of one child of the tree and the enter of the next are both in by then.
	internal static void Post(Element element, Action action) => Dispatcher.UIThread.Post(action, DispatcherPriority.Input);

	internal static IDisposable StartTimer(TimeSpan interval, Action tick)
	{
		DispatcherTimer timer = new() { Interval = interval };

		timer.Tick += (_, _) => tick();
		timer.Start();

		return new TimerHandle(timer);
	}

	// The view takes the keys once, and the surface takes the pointer and the drops again each time a template gives the view a new canvas.
	internal static void AttachKeyInput(Element view, TreeListInputHooks hooks)
	{
		view.KeyDown += (_, e) =>
		{
			InputModifiers modifiers = ReadModifiers(e.KeyModifiers, OperatingSystem.IsMacOS());

			if (hooks.Key(new TreeListKeyInput(MapKey(e.Key, modifiers), Text: null, modifiers)))
				e.Handled = true;
		};

		view.TextInput += (_, e) =>
		{
			if (
				!string.IsNullOrEmpty(e.Text)
				&& !char.IsControl(e.Text[0])
				&& hooks.Key(new TreeListKeyInput(Key: null, e.Text, InputModifiers.None))
			)
			{
				e.Handled = true;
			}
		};
	}

	internal static void AttachSurfaceInput(Element surface, TreeListInputHooks hooks)
	{
		surface.PointerPressed += (_, e) =>
			hooks.Pressed(ReadPointer(e, surface, isPrimary: e.GetCurrentPoint(surface).Properties.IsLeftButtonPressed, clickCount: e.ClickCount));

		surface.PointerMoved += (_, e) =>
			hooks.Moved(ReadPointer(e, surface, isPrimary: e.GetCurrentPoint(surface).Properties.IsLeftButtonPressed, clickCount: 0));

		surface.PointerReleased += (_, e) =>
			hooks.Released(ReadPointer(e, surface, isPrimary: e.InitialPressMouseButton == MouseButton.Left, clickCount: 0));

		surface.PointerCaptureLost += (_, _) => hooks.CaptureLost();
		surface.PointerWheelChanged += (_, e) => hooks.Wheel(e.Delta.Y > 0.0 ? -1 : 1);

		_ = SystemDrag.AttachTarget(target: surface, dragOver: hooks.DragOver, dragLeave: hooks.DragLeave, drop: hooks.Drop);
	}

	private static TreeListPointerInput ReadPointer(PointerEventArgs e, Element surface, bool isPrimary, int clickCount)
	{
		Point position = e.GetPosition(surface);

		return new TreeListPointerInput(
			X: position.X,
			Y: position.Y,
			Modifiers: ReadModifiers(e.KeyModifiers, OperatingSystem.IsMacOS()),
			isPrimary,
			clickCount,
			Source: e
		);
	}

	// The modifier that toggles a selection is the command key of the platform: Control, and Command on macOS, where Avalonia reports it as Meta and
	// the Control key stands for the secondary click. The two swap places there, so the engine-free code reads one meaning.
	internal static InputModifiers ReadModifiers(KeyModifiers keys, bool isMacOS)
	{
		(KeyModifiers command, KeyModifiers other) = isMacOS ? (KeyModifiers.Meta, KeyModifiers.Control) : (KeyModifiers.Control, KeyModifiers.Meta);

		InputModifiers modifiers = InputModifiers.None;

		if (keys.HasFlag(command))
			modifiers |= InputModifiers.Primary;

		if (keys.HasFlag(KeyModifiers.Shift))
			modifiers |= InputModifiers.Shift;

		if (keys.HasFlag(KeyModifiers.Alt))
			modifiers |= InputModifiers.Alt;

		if (keys.HasFlag(other))
			modifiers |= InputModifiers.Secondary;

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
			Key.A when modifiers.HasFlag(InputModifiers.Primary) => TreeListKeyKind.SelectAll,
			Key.X when IsCommandChord(modifiers) => TreeListKeyKind.Cut,
			Key.C when IsCommandChord(modifiers) => TreeListKeyKind.Copy,
			Key.V when IsCommandChord(modifiers) => TreeListKeyKind.Paste,
			Key.F when IsCommandChord(modifiers) => TreeListKeyKind.Filter,
			_ => null,
		};
	}

	// Control, or Command on macOS, with the letter alone: Shift or Alt makes the stroke another shortcut of the application.
	private static bool IsCommandChord(InputModifiers modifiers)
	{
		return (modifiers.HasFlag(InputModifiers.Primary) || modifiers.HasFlag(InputModifiers.Secondary))
			&& !modifiers.HasFlag(InputModifiers.Shift)
			&& !modifiers.HasFlag(InputModifiers.Alt);
	}

	private sealed class TimerHandle(DispatcherTimer timer) : IDisposable
	{
		public void Dispose() => timer.Stop();
	}
}
