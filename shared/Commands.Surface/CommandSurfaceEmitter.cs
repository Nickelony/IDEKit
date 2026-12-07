#if AVALONIA
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Toolbar = Avalonia.Controls.StackPanel;

namespace Nickelony.Toolkit.Commands.Surface.Avalonia;

#else
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using Toolbar = System.Windows.Controls.ToolBar;

namespace Nickelony.Toolkit.Commands.Surface.Wpf;

#endif // AVALONIA

/// <summary>
/// Writes the menus and the toolbars of a <see cref="CommandSurface"/> as controls that follow the surface.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// A menu item binds to the <see cref="SurfaceCommand.Command"/>, so the control enables with it, and the emitter
/// copies the text, the shortcut and the checked state onto the item whenever the command changes.
/// </description>
/// </item>
/// <item>
/// <description>
/// Every entry of the surface gets a control, and the emitter shows or hides it from <see cref="SurfaceEntry.IsVisible"/>, so
/// a command that its context does not support is hidden with the separators and the submenus that would be left empty, and
/// it shows again, with no rebuild, when the context supports it.
/// </description>
/// </item>
/// <item>
/// <description>
/// A menu item and a toolbar button carry the automation name (the title), the accelerator key (the shortcut text) and, while
/// the command is unavailable, the help text (the reason), so an icon-only button has an accessible name. The emitter writes
/// them again whenever the command changes.
/// </description>
/// </item>
/// <item>
/// <description>
/// The controls belong to the UI thread, so a host that raises notices or changes the catalog on another thread
/// configures a dispatcher.
/// </description>
/// </item>
/// <item>
/// <description>
/// A control follows the surface from its creation until it leaves its window, so a closed window does not stay
/// alive through the surface. A control that is shown again is written from the surface at once, and a control
/// that was never shown follows the surface until it is.
/// </description>
/// </item>
/// </list>
/// The
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/CommandsSurfacesGuide.md#menus-and-toolbars">commands surfaces guide</see>
/// states how a checked item and an open menu follow their command.
/// </remarks>
public static class CommandSurfaceEmitter
{
	/// <summary>Writes the menu bar of a surface.</summary>
	/// <param name="surface">The surface whose menus the bar lists.</param>
	/// <param name="createIcon">
	/// Creates the icon for a command from its icon key, or <see langword="null"/> to show no icons.
	/// </param>
	/// <returns>The menu bar, which fills itself again when the surface is rebuilt.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="surface"/> is <see langword="null"/>.</exception>
	public static Menu CreateMenu(CommandSurface surface, Func<string, object?>? createIcon = null)
	{
		ArgumentNullException.ThrowIfNull(surface);

		var menu = new Menu();
		var subscription = new SurfaceSubscription(surface, current => FillMenu(menu, surface, subscription: current, createIcon));

#if AVALONIA
		menu.AddHandler(MenuItem.SubmenuOpenedEvent, new EventHandler<RoutedEventArgs>((_, _) => surface.Refresh()));

		menu.AttachedToVisualTree += (_, _) => subscription.Attach();
		menu.DetachedFromVisualTree += (_, _) => subscription.Detach();
#else
		menu.AddHandler(MenuItem.SubmenuOpenedEvent, new RoutedEventHandler((_, _) => surface.Refresh()));

		menu.Loaded += (_, _) => subscription.Attach();
		menu.Unloaded += (_, _) => subscription.Detach();
#endif // AVALONIA

		subscription.Attach();

		return menu;
	}

	/// <summary>Writes one toolbar of a surface.</summary>
	/// <param name="surface">The surface whose toolbar the control lists.</param>
	/// <param name="name">The name that the placements of the commands give the toolbar.</param>
	/// <param name="createIcon">
	/// Creates the icon for a command from its icon key, or <see langword="null"/> to show the title.
	/// </param>
	/// <param name="createContent">
	/// Creates the content of the button of a command from the command, whose <see cref="SurfaceCommand.CommandId"/>,
	/// <see cref="SurfaceCommand.IconKey"/> and <see cref="SurfaceCommand.Placement"/> tell it apart, or <see langword="null"/> to
	/// leave every button to <paramref name="createIcon"/>.
	/// </param>
	/// <returns>
	/// The toolbar, which is empty when the surface has none of that name and fills itself again when the surface
	/// is rebuilt.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="surface"/> or <paramref name="name"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// A button takes the first content that exists: what <paramref name="createContent"/> returns for its command, the icon that
	/// <paramref name="createIcon"/> makes for its icon key, then its title. Each function runs again when the surface is rebuilt.
	/// </remarks>
	public static Toolbar CreateToolbar(
		CommandSurface surface,
		string name,
		Func<string, object?>? createIcon = null,
		Func<SurfaceCommand, object?>? createContent = null
	)
	{
		ArgumentNullException.ThrowIfNull(surface);
		ArgumentNullException.ThrowIfNull(name);

#if AVALONIA
		var toolbar = new Toolbar { Orientation = Orientation.Horizontal, Spacing = 2 };
#else
		var toolbar = new Toolbar();
#endif

		var subscription = new SurfaceSubscription(surface, current => FillToolbar(toolbar, surface, name, subscription: current, createIcon, createContent));

#if AVALONIA
		toolbar.AttachedToVisualTree += (_, _) => subscription.Attach();
		toolbar.DetachedFromVisualTree += (_, _) => subscription.Detach();
#else
		toolbar.Loaded += (_, _) => subscription.Attach();
		toolbar.Unloaded += (_, _) => subscription.Detach();
#endif // AVALONIA

		subscription.Attach();

		return toolbar;
	}

	/// <summary>Writes a context menu that asks the host for its entries each time it opens.</summary>
	/// <param name="surface">The surface that supplies the commands.</param>
	/// <param name="getEntries">
	/// Returns the commands, separators and submenus of the menu for the state of the host now. It runs on the UI
	/// thread when the menu is about to open.
	/// </param>
	/// <param name="createIcon">
	/// Creates the icon for a command from its icon key, or <see langword="null"/> to show no icons.
	/// </param>
	/// <returns>The context menu, which a host assigns to the <c>ContextMenu</c> of a control.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="surface"/> or <paramref name="getEntries"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// The menu is written each time it opens, from the entries of that moment and the state of the commands
	/// then, and it opens on a right click and on the menu key of the control it belongs to, which is the toolkit's
	/// own behavior for a <c>ContextMenu</c>. An empty list, or a list whose commands the context does not support,
	/// does not open it. The surface follows the commands of an open menu until it closes, so the menu holds
	/// nothing of the surface while it is closed. An implicit <c>ContextMenu</c> style of the host applies to it.
	/// </remarks>
	public static ContextMenu CreateContextMenu(
		CommandSurface surface,
		Func<IReadOnlyList<ContextMenuEntry>> getEntries,
		Func<string, object?>? createIcon = null
	)
	{
		ArgumentNullException.ThrowIfNull(surface);
		ArgumentNullException.ThrowIfNull(getEntries);

#if AVALONIA
		var menu = new ContextMenu();
		var session = new ContextMenuSession(menu, surface, getEntries, createIcon);

		menu.Opening += (_, e) => e.Cancel = !session.TryBegin();
		menu.Closed += (_, _) => session.End();
#else
		var menu = new EmittedContextMenu();
		var session = new ContextMenuSession(menu, surface, getEntries, createIcon);

		menu.Session = session;
#endif // AVALONIA

		return menu;
	}

	private static void FillMenu(Menu menu, CommandSurface surface, SurfaceSubscription subscription, Func<string, object?>? createIcon)
	{
		menu.Items.Clear();

		foreach (SurfaceMenu surfaceMenu in surface.Menus)
			menu.Items.Add(CreateMenuItem(surfaceMenu, subscription, createIcon));
	}

	private static void FillToolbar(
		Toolbar toolbar,
		CommandSurface surface,
		string name,
		SurfaceSubscription subscription,
		Func<string, object?>? createIcon,
		Func<SurfaceCommand, object?>? createContent
	)
	{
#if AVALONIA
		toolbar.Children.Clear();
#else
		toolbar.Items.Clear();
#endif

		SurfaceToolbar? surfaceToolbar = surface.Toolbars.FirstOrDefault(candidate => candidate.Name == name);

		if (surfaceToolbar is null)
			return;

		// The band hides while no button of it shows, as a menu does, so a toolbar of unsupported commands leaves no empty strip. The emitter
		// undoes only a hide it made itself, so a toolbar that the host hid stays hidden through a rebuild of the surface.
		void SetBandVisibility()
		{
#if AVALONIA
			bool isShown = toolbar.IsVisible;
#else
			bool isShown = toolbar.Visibility == Visibility.Visible;
#endif

			bool isWanted = surfaceToolbar.IsVisible;

			if (isWanted == isShown)
			{
				// A band that shows is no longer one that the emitter hid.
				if (isWanted)
					subscription.HidesBand = false;

				return;
			}

			// The band is hidden and the surface wants it shown: it stays hidden unless the emitter is the one that hid it.
			if (isWanted && !subscription.HidesBand)
				return;

			subscription.HidesBand = !isWanted;

#if AVALONIA
			toolbar.IsVisible = isWanted;
#else
			toolbar.Visibility = isWanted ? Visibility.Visible : Visibility.Collapsed;
#endif
		}

		SetBandVisibility();
		subscription.WatchBand(surfaceToolbar, (_, _) => SetBandVisibility());

		foreach (SurfaceEntry entry in surfaceToolbar.Entries)
		{
#if AVALONIA
			toolbar.Children.Add(CreateToolbarControl(entry, subscription, createIcon, createContent));
#else
			toolbar.Items.Add(CreateToolbarControl(entry, subscription, createIcon, createContent));
#endif
		}
	}

	private static MenuItem CreateMenuItem(SurfaceMenu surfaceMenu, SurfaceSubscription subscription, Func<string, object?>? createIcon)
	{
		var item = new MenuItem { Header = surfaceMenu.HeaderText };

		foreach (SurfaceEntry entry in surfaceMenu.Entries)
			item.Items.Add(CreateEntry(entry, subscription, createIcon));

		return ShowOrHide(item, surfaceMenu, subscription);
	}

	private static object CreateEntry(SurfaceEntry entry, SurfaceSubscription subscription, Func<string, object?>? createIcon)
	{
		return entry switch
		{
			SurfaceMenu submenu => CreateMenuItem(submenu, subscription, createIcon),
			SurfaceCommand command => CreateCommandItem(command, subscription, createIcon),
			SurfaceSeparator separator => ShowOrHide(new Separator(), separator, subscription),
			_ => throw new InvalidOperationException("The surface holds an entry of an unknown kind."),
		};
	}

	private static MenuItem CreateCommandItem(SurfaceCommand command, SurfaceSubscription subscription, Func<string, object?>? createIcon)
	{
		var item = new MenuItem { Command = command.Command };

		if (command.IconKey is { } iconKey && createIcon?.Invoke(iconKey) is { } icon)
			item.Icon = icon;

#if AVALONIA
		// The shortcut and the title share one header, because the Avalonia menu item shows the text of a key gesture and not a host's text.
		var shortcut = new TextBlock
		{
			Margin = new Thickness(left: 32, top: 0, right: 0, bottom: 0),
			Opacity = 0.6,
			VerticalAlignment = VerticalAlignment.Center,
		};

		var title = new AccessText { VerticalAlignment = VerticalAlignment.Center };
		var header = new DockPanel();

		DockPanel.SetDock(shortcut, Dock.Right);

		header.Children.Add(shortcut);
		header.Children.Add(title);

		item.Header = header;

		if (command.IsCheckable)
			item.ToggleType = MenuItemToggleType.CheckBox;

		void SetItemState()
		{
			title.Text = command.HeaderText;
			SetAutomation(item, command);

			shortcut.Text = command.ShortcutText;
			item.IsChecked = command.IsChecked;

			// An item inside a menu that is not displayed does not follow the CanExecuteChanged of its command, so the state is written too.
			item.IsEnabled = command.IsEnabled;

			ToolTip.SetTip(item, command.IsEnabled ? null : command.UnavailableReason);
		}

		// A click toggles a checkable item by itself, so the state of the command is written back once the click is done.
		item.Click += (_, _) => Dispatcher.UIThread.Post(SetItemState);
#else
		// A checkable item has a toggle state for automation, which an item that no command checks has none of.
		item.IsCheckable = command.IsCheckable;

		void SetItemState()
		{
			item.Header = command.HeaderText;
			item.InputGestureText = command.ShortcutText;
			SetAutomation(item, command);

			item.IsChecked = command.IsChecked;

			// An item inside a menu that is not displayed does not follow the CanExecuteChanged of its command, so the state is written too.
			item.IsEnabled = command.IsEnabled;
			item.ToolTip = command.IsEnabled ? null : command.UnavailableReason;
		}

		// A click toggles a checkable item by itself, so the state of the command is written back once the click is done.
		if (command.IsCheckable)
			item.Click += (_, _) => item.Dispatcher.BeginInvoke(SetItemState, DispatcherPriority.Background);
#endif // AVALONIA

		SetItemState();
		subscription.Watch(command, (_, _) => SetItemState());

		return ShowOrHide(item, command, subscription);
	}

	private static Control CreateToolbarControl(
		SurfaceEntry entry,
		SurfaceSubscription subscription,
		Func<string, object?>? createIcon,
		Func<SurfaceCommand, object?>? createContent
	)
	{
		if (entry is not SurfaceCommand command)
		{
#if AVALONIA
			return ShowOrHide(
				new Border
				{
					Width = 1,
					Margin = new Thickness(4, 2),
					Background = Brushes.Gray,
					Opacity = 0.5,
				},
				entry,
				subscription
			);
#else
			return ShowOrHide(new Separator(), entry, subscription);
#endif
		}

		object content = createContent?.Invoke(command) ?? (command.IconKey is { } iconKey ? createIcon?.Invoke(iconKey) : null) ?? command.Title;

		if (command.IsCheckable)
		{
			var toggle = new ToggleButton { Command = command.Command, Content = content };

			void SetToggleState()
			{
				SetTip(toggle, command);
				SetAutomation(toggle, command);

				toggle.IsChecked = command.IsChecked;
			}

			SetToggleState();
			subscription.Watch(command, (_, _) => SetToggleState());

			// A toggle button flips itself on a click, so the state of the command is written back once the click is done.
#if AVALONIA
			toggle.Click += (_, _) => Dispatcher.UIThread.Post(SetToggleState);
#else
			toggle.Click += (_, _) => toggle.Dispatcher.BeginInvoke(SetToggleState, DispatcherPriority.Background);
#endif

			return ShowOrHide(toggle, command, subscription);
		}

		var button = new Button { Command = command.Command, Content = content };

		void SetButtonState()
		{
			SetTip(button, command);
			SetAutomation(button, command);
		}

		SetButtonState();
		subscription.Watch(command, (_, _) => SetButtonState());

		return ShowOrHide(button, command, subscription);
	}

	// A control is made for every entry and shown or hidden from the answer of the surface, so a command that its context stops supporting or starts
	// supporting needs no rebuild, and the separator next to it follows with it.
	private static TControl ShowOrHide<TControl>(TControl control, SurfaceEntry entry, SurfaceSubscription subscription)
		where TControl : Control
	{
		void SetVisibility()
		{
#if AVALONIA
			control.IsVisible = entry.IsVisible;
#else
			control.Visibility = entry.IsVisible ? Visibility.Visible : Visibility.Collapsed;
#endif
		}

		SetVisibility();
		subscription.WatchVisibility(entry, (_, _) => SetVisibility());

		return control;
	}

	// A screen reader reads these from the control, and an icon-only button has no other name.
	private static void SetAutomation(Control control, SurfaceCommand command)
	{
		AutomationProperties.SetName(control, command.Title);
		AutomationProperties.SetAcceleratorKey(control, command.ShortcutText);
		AutomationProperties.SetHelpText(control, command.IsEnabled ? string.Empty : command.UnavailableReason ?? string.Empty);
	}

	private static void SetTip(Control control, SurfaceCommand command)
	{
		string shortcut = command.ShortcutText.Length > 0 ? $" ({command.ShortcutText})" : string.Empty;
		string tip = command.Title + shortcut;

#if AVALONIA
		ToolTip.SetTip(control, tip);
#else
		control.ToolTip = tip;
#endif
	}

	// One stay of a context menu: the model is built when the menu is about to open, so the entries and the states are those of that moment, and it
	// is released when the menu closes, so the surface keeps no command of a menu nobody sees.
	private sealed class ContextMenuSession(
		ContextMenu menu,
		CommandSurface surface,
		Func<IReadOnlyList<ContextMenuEntry>> getEntries,
		Func<string, object?>? createIcon
	)
	{
		private SurfaceContextMenu? _model;
		private SurfaceSubscription? _subscription;

		// Fills the menu and tells whether it has anything to show.
		internal bool TryBegin()
		{
			End();

			SurfaceContextMenu model = surface.CreateContextMenu(getEntries());

			// A list whose commands the context does not support has nothing to show, as an empty list has not.
			if (!model.Entries.Any(entry => entry.IsVisible))
			{
				model.Dispose();
				return false;
			}

			_model = model;
			_subscription = new SurfaceSubscription(surface, current => FillContextMenu(menu, model, subscription: current, createIcon));

			_subscription.Attach();

			return true;
		}

		internal void End()
		{
			_subscription?.Detach();
			_subscription = null;

			_model?.Dispose();
			_model = null;
		}
	}

	private static void FillContextMenu(
		ContextMenu menu,
		SurfaceContextMenu model,
		SurfaceSubscription subscription,
		Func<string, object?>? createIcon
	)
	{
		menu.Items.Clear();

		foreach (SurfaceEntry entry in model.Entries)
			menu.Items.Add(CreateEntry(entry, subscription, createIcon));
	}

#if !AVALONIA
	// WPF has no event before a ContextMenu opens, so the menu fills itself as its IsOpen turns true, ahead of the popup that measures it. It ends
	// its stay as IsOpen turns false, because the Closed event waits for the popup to finish closing.
	private sealed class EmittedContextMenu : ContextMenu
	{
		internal ContextMenuSession? Session { get; set; }

		internal EmittedContextMenu()
		{
			// WPF looks up an implicit style by the exact type of the element, so the subclass asks for the style of its base by reference.
			SetResourceReference(StyleProperty, typeof(ContextMenu));
		}

		protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
		{
			bool isOpening = e.Property == IsOpenProperty && e.NewValue is true;

			if (isOpening && Session is { } session && !session.TryBegin())
			{
				// An empty menu stays closed; the property is set back once this change has run.
				Dispatcher.BeginInvoke(() => IsOpen = false, DispatcherPriority.Send);
			}

			base.OnPropertyChanged(e);

			if (e.Property == IsOpenProperty && e.NewValue is false)
				Session?.End();
		}
	}
#endif // AVALONIA

	// The surface and its commands outlive a window, so every handler an emitted control registers on them goes through here, and a control that
	// leaves its window releases them all. Attaching again writes the control from the surface, because it missed the changes made while it was away.
	private sealed class SurfaceSubscription
	{
		private readonly CommandSurface _surface;
		private readonly Action<SurfaceSubscription> _fill;
		private readonly List<Action> _releases = [];

		private bool _isAttached;

		// Whether the emitter collapsed the band itself, as against the host, so that only its own hide is undone.
		internal bool HidesBand { get; set; }

		internal SurfaceSubscription(CommandSurface surface, Action<SurfaceSubscription> fill)
		{
			_surface = surface;
			_fill = fill;
		}

		internal void Attach()
		{
			if (_isAttached)
				return;

			_isAttached = true;
			_surface.Rebuilt += HandleRebuilt;

			Fill();
		}

		internal void Detach()
		{
			if (!_isAttached)
				return;

			_isAttached = false;
			_surface.Rebuilt -= HandleRebuilt;

			ReleaseCommands();
		}

		internal void Watch(SurfaceCommand command, EventHandler handler)
		{
			command.Changed += handler;
			_releases.Add(() => command.Changed -= handler);
		}

		internal void WatchBand(SurfaceToolbar band, EventHandler handler)
		{
			band.VisibilityChanged += handler;
			_releases.Add(() => band.VisibilityChanged -= handler);
		}

		internal void WatchVisibility(SurfaceEntry entry, EventHandler handler)
		{
			entry.VisibilityChanged += handler;
			_releases.Add(() => entry.VisibilityChanged -= handler);
		}

		private void HandleRebuilt(object? sender, EventArgs e) => Fill();

		private void Fill()
		{
			ReleaseCommands();
			_fill(this);
		}

		private void ReleaseCommands()
		{
			foreach (Action release in _releases)
				release();

			_releases.Clear();
		}
	}
}
