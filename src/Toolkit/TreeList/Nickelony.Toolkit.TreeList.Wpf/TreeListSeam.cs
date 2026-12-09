using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Element = System.Windows.FrameworkElement;

namespace Nickelony.Toolkit.TreeList.Wpf;

/// <summary>
/// Gives the shared tree list view its WPF calls: the input events, the scroll bar, the rename box and the clipboard.
/// </summary>
/// <remarks>
/// The drag of the operating system, the reading of a drop and the preview
/// belong to <c>Nickelony.Toolkit.DragAndDrop.Wpf</c>. The Avalonia seam declares the same members, so the shared view
/// reads one set of names.
/// </remarks>
internal static class TreeListSeam
{
	private const string PreferredDropEffectFormat = "Preferred DropEffect";

	private static readonly RotateTransform s_quarterTurn = CreateQuarterTurn();

	internal static void SetToolTip(Element element, string? text) => element.ToolTip = text;

	// Shows a text with the highlighted runs of its matched characters bold, or as plain text when no run is highlighted.
	internal static void SetRuns(TextBlock block, string text, IReadOnlyList<HighlightRun> runs)
	{
		block.Inlines.Clear();

		if (!runs.Any(run => run.IsHighlighted))
		{
			block.Text = text;
			return;
		}

		foreach ((string runText, bool isHighlighted) in runs)
			block.Inlines.Add(new Run(runText) { FontWeight = isHighlighted ? FontWeights.Bold : FontWeights.Normal });
	}

	// Makes a text block draw with the foreground of an element, which it would otherwise inherit, so a TextBlock style of the host cannot override it.
	// A binding of WPF holds its source weakly, so a block that leaves needs no release and there is no subscription to return.
	internal static IDisposable? BindForeground(TextBlock block, Control owner)
	{
		_ = block.SetBinding(TextBlock.ForegroundProperty, new Binding(nameof(Control.Foreground)) { Source = owner });

		return null;
	}

	// The font size that a host sets for the triangle that expands a row, which is absent while the triangle takes the font of the list.
	internal static bool TryGetExpanderFontSize(Element owner, out double size)
	{
		if (owner.TryFindResource(TreeListResourceKeys.TreeListRowElementExpanderFontSize) is double found)
		{
			size = found;
			return true;
		}

		size = 0.0;
		return false;
	}

	// The element turns around the middle of its own bounds, which the template sets as the origin of the transform.
	internal static void SetQuarterTurn(Element element, bool isTurned) => element.RenderTransform = isTurned ? s_quarterTurn : Transform.Identity;

	internal static double GetWidth(Element element) => element.ActualWidth;

	internal static double GetHeight(Element element) => element.ActualHeight;

	// The height that an element wants for its content, which a place for it depends on before the layout pass that sizes it.
	internal static double MeasureHeight(Element element)
	{
		element.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
		return element.DesiredSize.Height;
	}

	internal static void SetVisible(Element element, bool isVisible) => element.Visibility = isVisible ? Visibility.Visible : Visibility.Collapsed;

	internal static void SetZIndex(Element element, int zIndex) => Panel.SetZIndex(element, zIndex);

	internal static void SetMargin(Element element, double horizontal, double vertical) =>
		element.Margin = new Thickness(left: horizontal, top: vertical, right: horizontal, bottom: vertical);

	// The left margin of the label part, which keeps the label clear of the icon; the other sides stay as the template has them.
	internal static void SetLeftMargin(Element element, double left)
	{
		Thickness margin = element.Margin;

		element.Margin = new Thickness(left, margin.Top, margin.Right, margin.Bottom);
	}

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

	// A row element that joins a list in a window has its template at once, so the parts exist when the first row binds.
	internal static void ApplyTemplate(Element element) => _ = element.ApplyTemplate();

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

	internal static void CapturePointer(Element element, object? source) => _ = element.CaptureMouse();

	internal static void ReleasePointer(Element element, object? source)
	{
		if (element.IsMouseCaptured)
			element.ReleaseMouseCapture();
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

	internal static void SelectRange(TextBox box, int start, int length) => box.Select(start, length);

	// The distance from the left edge of the box to where its first character draws, which holds the border, the padding and any inset of the
	// template of the host. The box is measured and arranged at the given width and its own height when no layout pass reached it yet, and the
	// horizontal scroll of the text is taken out, so the answer does not depend on how far a long name has scrolled. The result is false while
	// the box has no layout to read.
	internal static bool TryGetTextInset(TextBox box, double width, out double inset)
	{
		inset = 0.0;

		if (double.IsNaN(box.Height))
			return false;

		if (!box.IsArrangeValid || box.ActualWidth <= 0.0)
		{
			box.Measure(new Size(width, box.Height));
			box.Arrange(new Rect(x: 0.0, y: 0.0, width, box.Height));

			// The arrange put the box at the origin, so the canvas arranges it again, whether or not anything else changed.
			(VisualTreeHelper.GetParent(box) as UIElement)?.InvalidateArrange();
		}

		Rect first = box.GetRectFromCharacterIndex(0);

		if (first.IsEmpty || double.IsInfinity(first.Left) || double.IsNaN(first.Left))
			return false;

		inset = first.Left + box.HorizontalOffset;
		return true;
	}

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
		box.AddHandler(
			TextCompositionManager.TextInputEvent,
			new TextCompositionEventHandler((_, _) => compositionChanged(false)),
			handledEventsToo: true
		);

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
	internal static Task InvokeAsync(Element owner, Func<Task> workAsync) =>
		owner.Dispatcher.CheckAccess() ? workAsync() : owner.Dispatcher.InvokeAsync(workAsync).Task.Unwrap();

	internal static Task<T> InvokeAsync<T>(Element owner, Func<Task<T>> workAsync) =>
		owner.Dispatcher.CheckAccess() ? workAsync() : owner.Dispatcher.InvokeAsync(workAsync).Task.Unwrap();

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

	// The work runs after the input that is already waiting, so the leave of one child of the tree and the enter of the next are both in by then.
	internal static void Post(Element element, Action action) => _ = element.Dispatcher.BeginInvoke(DispatcherPriority.Input, action);

	internal static IDisposable StartTimer(TimeSpan interval, Action tick)
	{
		DispatcherTimer timer = new(DispatcherPriority.Input) { Interval = interval };

		timer.Tick += (_, _) => tick();
		timer.Start();

		return new TimerHandle(timer);
	}

	// The view takes the keys once, and the surface takes the pointer and the drops again each time a template gives the view a new canvas.
	internal static void AttachKeyInput(Element view, TreeListInputHooks hooks)
	{
		view.KeyDown += (_, e) =>
		{
			InputModifiers modifiers = ReadModifiers(Keyboard.Modifiers);

			if (hooks.Key(new TreeListKeyInput(MapKey(e.Key, modifiers), Text: null, modifiers)))
				e.Handled = true;
		};

		view.TextInput += (_, e) =>
		{
			if (
				!string.IsNullOrEmpty(e.Text)
				&& !char.IsControl(e.Text[0])
				&& hooks.Key(new TreeListKeyInput(Key: null, e.Text, ReadModifiers(Keyboard.Modifiers)))
			)
			{
				e.Handled = true;
			}
		};
	}

	internal static void AttachSurfaceInput(Element surface, TreeListInputHooks hooks)
	{
		surface.MouseDown += (_, e) =>
			hooks.Pressed(ReadPointer(e, surface, isPrimary: e.ChangedButton == MouseButton.Left, clickCount: e.ClickCount));

		surface.MouseMove += (_, e) => hooks.Moved(ReadPointer(e, surface, isPrimary: e.LeftButton == MouseButtonState.Pressed, clickCount: 0));
		surface.MouseUp += (_, e) => hooks.Released(ReadPointer(e, surface, isPrimary: e.ChangedButton == MouseButton.Left, clickCount: 0));
		surface.LostMouseCapture += (_, _) => hooks.CaptureLost();
		surface.MouseWheel += (_, e) => hooks.Wheel(e.Delta > 0 ? -1 : 1);

		_ = SystemDrag.AttachTarget(target: surface, dragOver: hooks.DragOver, dragLeave: hooks.DragLeave, drop: hooks.Drop);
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
			modifiers |= InputModifiers.Primary;

		if (keys.HasFlag(ModifierKeys.Shift))
			modifiers |= InputModifiers.Shift;

		if (keys.HasFlag(ModifierKeys.Alt))
			modifiers |= InputModifiers.Alt;

		if (keys.HasFlag(ModifierKeys.Windows))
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

	// Control with the letter alone: Shift or Alt makes the stroke another shortcut of the application.
	private static bool IsCommandChord(InputModifiers modifiers) =>
		modifiers.HasFlag(InputModifiers.Primary) && !modifiers.HasFlag(InputModifiers.Shift) && !modifiers.HasFlag(InputModifiers.Alt);

	private static RotateTransform CreateQuarterTurn()
	{
		RotateTransform turn = new(90.0);

		turn.Freeze();
		return turn;
	}

	private sealed class TimerHandle(DispatcherTimer timer) : IDisposable
	{
		public void Dispose() => timer.Stop();
	}
}
