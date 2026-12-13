using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using AvalonDock;

namespace Nickelony.Toolkit.Docking.AvalonDock.Wpf;

/// <summary>
/// Puts an icon before each item of the menu that AvalonDock shows for a panel, from the icon hook of the host
/// or from the default glyph of the item, and takes the icons away again when it is disposed.
/// </summary>
/// <remarks>
/// <para>
/// The menu is a context menu that the theme of the manager gives,
/// so the applier follows <see cref="DockingManager.AnchorableContextMenu"/> and puts the icons on whichever
/// menu the manager has. It names an item by the command that the item binds, because the menus of the themes bind
/// one command of the layout item to each item, and the menu keeps its items, their order and their commands.
/// </para>
/// <para>
/// An icon that the theme or the host put on an item stays: the applier replaces only an icon that it made.
/// </para>
/// </remarks>
internal sealed class PanelMenuIconApplier : IDisposable
{
	private const double IconSize = 16;
	private const double DisabledOpacity = 0.4;

	private static readonly DependencyPropertyDescriptor s_menu = DependencyPropertyDescriptor.FromProperty(
		DockingManager.AnchorableContextMenuProperty,
		typeof(DockingManager)
	);

	private readonly DockingManager _manager;
	private readonly Func<DockedPanelMenuItemKind, ImageSource?>? _getIcon;
	private readonly bool _showDefaults;
	private readonly ILogger _logger;
	private readonly Style _disabledStyle;
	private readonly Dictionary<MenuItem, AppliedIcon> _applied = [];
	private readonly HashSet<DockedPanelMenuItemKind> _faultedKinds = [];

	private ContextMenu? _menu;
	private bool _isDisposed;

	/// <param name="manager">The manager whose menu of a panel gets the icons.</param>
	/// <param name="getIcon">The host's icon of an item, or <see langword="null"/> to give none.</param>
	/// <param name="showDefaults">
	/// Whether an item that the host gives no icon shows the default glyph of its kind.
	/// </param>
	/// <param name="logger">Receives the fault of the host's icon hook.</param>
	internal PanelMenuIconApplier(
		DockingManager manager,
		Func<DockedPanelMenuItemKind, ImageSource?>? getIcon,
		bool showDefaults,
		ILogger logger
	)
	{
		_manager = manager;
		_getIcon = getIcon;
		_showDefaults = showDefaults;
		_logger = logger;
		_disabledStyle = CreateDisabledStyle();

		// A presenter that neither gets icons from the host nor shows the glyphs leaves the menu to its theme.
		if (!IsActive)
			return;

		s_menu.AddValueChanged(manager, HandleMenuChanged);

		Apply();
	}

	private bool IsActive => _getIcon is not null || _showDefaults;

	/// <summary>Asks for the icon of each item of the menu that the manager has now and puts it on the item.</summary>
	internal void Apply()
	{
		if (_isDisposed || !IsActive || _manager.AnchorableContextMenu is not { } menu)
			return;

		if (!ReferenceEquals(menu, _menu))
		{
			Clear();
			_menu = menu;
		}

		foreach (MenuItem item in menu.Items.OfType<MenuItem>())
		{
			if (KindOf(item) is { } kind)
				ApplyTo(item, kind);
		}
	}

	public void Dispose()
	{
		if (_isDisposed)
			return;

		_isDisposed = true;

		if (IsActive)
			s_menu.RemoveValueChanged(_manager, HandleMenuChanged);

		Clear();
	}

	// Only the icon of the host is dimmed: its colors cannot follow the state of the item.
	private static Style CreateDisabledStyle()
	{
		var style = new Style(typeof(FrameworkElement));
		var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };

		disabled.Setters.Add(new Setter(UIElement.OpacityProperty, DisabledOpacity));
		style.Triggers.Add(disabled);

		return style;
	}

	// The menus of the themes bind the command of the layout item to each item, as Command="{Binding Path=FloatCommand}".
	private static DockedPanelMenuItemKind? KindOf(MenuItem item)
	{
		if (BindingOperations.GetBinding(item, MenuItem.CommandProperty)?.Path?.Path is not { } path)
			return null;

		return path[(path.LastIndexOf('.') + 1)..] switch
		{
			"FloatCommand" => DockedPanelMenuItemKind.Float,
			"DetachToWindowCommand" => DockedPanelMenuItemKind.DetachToWindow,
			"DockCommand" => DockedPanelMenuItemKind.Dock,
			"DockAsDocumentCommand" => DockedPanelMenuItemKind.DockAsDocument,
			"AutoHideCommand" => DockedPanelMenuItemKind.AutoHide,
			"CloseCommand" => DockedPanelMenuItemKind.Close,
			"HideCommand" => DockedPanelMenuItemKind.Hide,
			_ => null,
		};
	}

	private static ComponentResourceKey GlyphKeyOf(DockedPanelMenuItemKind kind)
	{
		return kind switch
		{
			DockedPanelMenuItemKind.Float => EditorAvalonDockResourceKeys.EditorAvalonDockPresenterPanelMenuFloatGeometry,
			DockedPanelMenuItemKind.DetachToWindow => EditorAvalonDockResourceKeys.EditorAvalonDockPresenterPanelMenuDetachToWindowGeometry,
			DockedPanelMenuItemKind.Dock => EditorAvalonDockResourceKeys.EditorAvalonDockPresenterPanelMenuDockGeometry,
			DockedPanelMenuItemKind.DockAsDocument => EditorAvalonDockResourceKeys.EditorAvalonDockPresenterPanelMenuDockAsDocumentGeometry,
			DockedPanelMenuItemKind.AutoHide => EditorAvalonDockResourceKeys.EditorAvalonDockPresenterPanelMenuAutoHideGeometry,
			DockedPanelMenuItemKind.Close => EditorAvalonDockResourceKeys.EditorAvalonDockPresenterPanelMenuCloseGeometry,
			DockedPanelMenuItemKind.Hide => EditorAvalonDockResourceKeys.EditorAvalonDockPresenterPanelMenuHideGeometry,
			_ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "The kind has no glyph."),
		};
	}

	private void HandleMenuChanged(object? sender, EventArgs e) => Apply();

	private void ApplyTo(MenuItem item, DockedPanelMenuItemKind kind)
	{
		_ = _applied.TryGetValue(item, out AppliedIcon? current);

		// An icon that the theme or the host put on the item stays.
		if (item.Icon is not null && !ReferenceEquals(item.Icon, current?.Element))
			return;

		ImageSource? source = GetHostIcon(kind);

		if (source is null && !_showDefaults)
		{
			Remove(item);
			return;
		}

		if (current is not null && ReferenceEquals(current.Source, source))
			return;

		UIElement element = source is null ? CreateGlyph(kind) : CreateImage(source);

		item.Icon = element;
		_applied[item] = new AppliedIcon(element, source);
	}

	private ImageSource? GetHostIcon(DockedPanelMenuItemKind kind)
	{
		try
		{
			return _getIcon?.Invoke(kind);
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			// A fault is logged once for each kind and menu, because the hook is asked again on every Refresh and a fault that stays
			// would flood the log.
			if (_faultedKinds.Add(kind))
				_logger.LogError(exception, "The icon hook of the panel menu threw for {Kind}, so the item shows no icon of the host.", kind);

			return null;
		}
	}

	private Image CreateImage(ImageSource source)
	{
		return new()
		{
			Source = source,
			Width = IconSize,
			Height = IconSize,
			Stretch = Stretch.Uniform,
			UseLayoutRounding = true,
			Style = _disabledStyle,
		};
	}

	// The glyph is drawn at one pixel in the color of the text of its item, which follows the theme and the disabled state of the item, so it needs
	// no dimming of its own. Its geometry is a resource, so a host maps it and a change reaches the open menu.
	private static Path CreateGlyph(DockedPanelMenuItemKind kind)
	{
		var glyph = new Path
		{
			Width = IconSize,
			Height = IconSize,
			Stretch = Stretch.None,
			StrokeThickness = 1,
			StrokeStartLineCap = PenLineCap.Round,
			StrokeEndLineCap = PenLineCap.Round,
			StrokeLineJoin = PenLineJoin.Round,
			SnapsToDevicePixels = true,
		};

		glyph.SetResourceReference(Path.DataProperty, GlyphKeyOf(kind));

		var foreground = new Binding { Path = new PropertyPath(TextElement.ForegroundProperty), RelativeSource = RelativeSource.Self };

		_ = glyph.SetBinding(Shape.StrokeProperty, foreground);

		return glyph;
	}

	private void Remove(MenuItem item)
	{
		if (_applied.Remove(item))
			item.ClearValue(MenuItem.IconProperty);
	}

	// Takes the icons that this applier made off the menu it put them on, so a menu that a theme shares keeps no icon of a presenter that is gone.
	private void Clear()
	{
		foreach ((MenuItem item, AppliedIcon icon) in _applied)
		{
			if (ReferenceEquals(item.Icon, icon.Element))
				item.ClearValue(MenuItem.IconProperty);
		}

		_applied.Clear();

		_faultedKinds.Clear();
		_menu = null;
	}

	private sealed record AppliedIcon(UIElement Element, ImageSource? Source);
}
