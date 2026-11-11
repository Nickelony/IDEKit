#if AVALONIACOMMANDS
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Toolbar = Avalonia.Controls.StackPanel;
#else
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using Toolbar = System.Windows.Controls.ToolBar;
#endif // AVALONIACOMMANDS

#if AVALONIACOMMANDS

namespace Nickelony.Toolkit.Commands.Surface.Avalonia;

#else

namespace Nickelony.Toolkit.Commands.Surface.Wpf;

#endif // AVALONIACOMMANDS

/// <summary>Writes the menus and the toolbars of a <see cref="CommandSurface"/> as controls that follow the surface.</summary>
/// <remarks>
/// <para>
/// A menu item binds to the <see cref="SurfaceCommand.Command"/> of its command, so the control enables and disables with the command,
/// and the emitter copies the text, the shortcut and the checked state of the command onto it each time the command raises a change. A checked item
/// shows the state of the command and not a toggle of its own, so the check mark follows the host.
/// </para>
/// <para>
/// A menu that opens asks the surface to refresh, so a command whose availability the host changed without a notice is accurate on display.
/// After a <see cref="CommandSurface.Rebuilt"/> the controls are written again from the new lists. The controls belong to the UI thread,
/// and the surface refreshes on the thread that raised the notice, so a runner that raises on another thread has a dispatcher configured.
/// </para>
/// <para>
/// A control follows the surface from its creation until it leaves its window, so a window that closes does not stay alive through the surface.
/// A control that is shown again is written from the surface at once, and a control that was never shown follows the surface until it is.
/// </para>
/// </remarks>
public static class CommandSurfaceEmitter
{
	/// <summary>Writes the menu bar of a surface.</summary>
	/// <param name="surface">The surface whose menus the bar lists.</param>
	/// <param name="createIcon">Creates the icon for a command from its icon key, or <see langword="null"/> to show no icons.</param>
	/// <returns>The menu bar, which fills itself again when the surface is rebuilt.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="surface"/> is <see langword="null"/>.</exception>
	public static Menu CreateMenu(CommandSurface surface, Func<string, object?>? createIcon = null)
	{
		ArgumentNullException.ThrowIfNull(surface);

		var menu = new Menu();
		var subscription = new SurfaceSubscription(surface, current => FillMenu(menu, surface, subscription: current, createIcon));

#if AVALONIACOMMANDS
		menu.AddHandler(MenuItem.SubmenuOpenedEvent, new EventHandler<RoutedEventArgs>((_, _) => surface.Refresh()));

		menu.AttachedToVisualTree += (_, _) => subscription.Attach();
		menu.DetachedFromVisualTree += (_, _) => subscription.Detach();
#else
		menu.AddHandler(MenuItem.SubmenuOpenedEvent, new RoutedEventHandler((_, _) => surface.Refresh()));

		menu.Loaded += (_, _) => subscription.Attach();
		menu.Unloaded += (_, _) => subscription.Detach();
#endif // AVALONIACOMMANDS

		subscription.Attach();

		return menu;
	}

	/// <summary>Writes one toolbar of a surface.</summary>
	/// <param name="surface">The surface whose toolbar the control lists.</param>
	/// <param name="name">The name that the placements of the commands give the toolbar.</param>
	/// <param name="createIcon">Creates the icon for a command from its icon key, or <see langword="null"/> to show the title.</param>
	/// <returns>The toolbar, which is empty when the surface has none of that name and fills itself again when the surface is rebuilt.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="surface"/> or <paramref name="name"/> is <see langword="null"/>.</exception>
	public static Toolbar CreateToolbar(CommandSurface surface, string name, Func<string, object?>? createIcon = null)
	{
		ArgumentNullException.ThrowIfNull(surface);
		ArgumentNullException.ThrowIfNull(name);

#if AVALONIACOMMANDS
		var toolbar = new Toolbar { Orientation = Orientation.Horizontal, Spacing = 2 };
#else
		var toolbar = new Toolbar();
#endif

		var subscription = new SurfaceSubscription(surface, current => FillToolbar(toolbar, surface, name, subscription: current, createIcon));

#if AVALONIACOMMANDS
		toolbar.AttachedToVisualTree += (_, _) => subscription.Attach();
		toolbar.DetachedFromVisualTree += (_, _) => subscription.Detach();
#else
		toolbar.Loaded += (_, _) => subscription.Attach();
		toolbar.Unloaded += (_, _) => subscription.Detach();
#endif // AVALONIACOMMANDS

		subscription.Attach();

		return toolbar;
	}

	private static void FillMenu(Menu menu, CommandSurface surface, SurfaceSubscription subscription, Func<string, object?>? createIcon)
	{
		menu.Items.Clear();

		foreach (SurfaceMenu surfaceMenu in surface.Menus)
			menu.Items.Add(CreateMenuItem(surfaceMenu, subscription, createIcon));
	}

	private static void FillToolbar(Toolbar toolbar, CommandSurface surface, string name, SurfaceSubscription subscription, Func<string, object?>? createIcon)
	{
#if AVALONIACOMMANDS
		toolbar.Children.Clear();
#else
		toolbar.Items.Clear();
#endif

		SurfaceToolbar? surfaceToolbar = surface.Toolbars.FirstOrDefault(candidate => candidate.Name == name);

		if (surfaceToolbar is null)
			return;

		foreach (SurfaceEntry entry in surfaceToolbar.Entries)
		{
#if AVALONIACOMMANDS
			toolbar.Children.Add(CreateToolbarControl(entry, subscription, createIcon));
#else
			toolbar.Items.Add(CreateToolbarControl(entry, subscription, createIcon));
#endif
		}
	}

	private static MenuItem CreateMenuItem(SurfaceMenu surfaceMenu, SurfaceSubscription subscription, Func<string, object?>? createIcon)
	{
		var item = new MenuItem { Header = surfaceMenu.HeaderText };

		foreach (SurfaceEntry entry in surfaceMenu.Entries)
		{
			object child = entry switch
			{
				SurfaceMenu submenu => CreateMenuItem(submenu, subscription, createIcon),
				SurfaceCommand command => CreateCommandItem(command, subscription, createIcon),
				SurfaceSeparator => new Separator(),
				_ => throw new InvalidOperationException("The surface holds an entry of an unknown kind."),
			};

			item.Items.Add(child);
		}

		return item;
	}

	private static MenuItem CreateCommandItem(SurfaceCommand command, SurfaceSubscription subscription, Func<string, object?>? createIcon)
	{
		var item = new MenuItem { Command = command.Command };

		if (command.IconId is { } iconId && createIcon?.Invoke(iconId) is { } icon)
			item.Icon = icon;

#if AVALONIACOMMANDS
		// The shortcut and the title share one header, because the Avalonia menu item shows the text of a key gesture and not a host's text.
		var shortcut = new TextBlock { Margin = new Thickness(left: 32, top: 0, right: 0, bottom: 0), Opacity = 0.6, VerticalAlignment = VerticalAlignment.Center };
		var title = new AccessText { VerticalAlignment = VerticalAlignment.Center };
		var header = new DockPanel();

		DockPanel.SetDock(shortcut, Dock.Right);

		header.Children.Add(shortcut);
		header.Children.Add(title);

		item.Header = header;

		if (command.IsCheckable)
			item.ToggleType = MenuItemToggleType.CheckBox;

		void Show()
		{
			title.Text = command.HeaderText;
			AutomationProperties.SetName(item, command.Title);

			shortcut.Text = command.ShortcutText;
			item.IsChecked = command.IsChecked;

			// An item inside a menu that is not displayed does not follow the CanExecuteChanged of its command, so the state is written too.
			item.IsEnabled = command.IsEnabled;

			ToolTip.SetTip(item, command.IsEnabled ? null : command.DisabledReason);
		}

		// A click toggles a checkable item by itself, so the state of the command is written back once the click is done.
		item.Click += (_, _) => Dispatcher.UIThread.Post(Show);
#else
		void Show()
		{
			item.Header = command.HeaderText;
			item.InputGestureText = command.ShortcutText;
			item.IsChecked = command.IsChecked;

			// An item inside a menu that is not displayed does not follow the CanExecuteChanged of its command, so the state is written too.
			item.IsEnabled = command.IsEnabled;
			item.ToolTip = command.IsEnabled ? null : command.DisabledReason;
		}
#endif // AVALONIACOMMANDS

		Show();
		subscription.Watch(command, (_, _) => Show());

		return item;
	}

	private static Control CreateToolbarControl(SurfaceEntry entry, SurfaceSubscription subscription, Func<string, object?>? createIcon)
	{
		if (entry is not SurfaceCommand command)
		{
#if AVALONIACOMMANDS
			return new Border
			{
				Width = 1,
				Margin = new Thickness(4, 2),
				Background = Brushes.Gray,
				Opacity = 0.5,
			};
#else
			return new Separator();
#endif
		}

		object content = command.IconId is { } iconId && createIcon?.Invoke(iconId) is { } icon ? icon : command.Title;

		if (command.IsCheckable)
		{
			var toggle = new ToggleButton { Command = command.Command, Content = content };

			void ShowToggle()
			{
				SetTip(toggle, command);
				toggle.IsChecked = command.IsChecked;
			}

			ShowToggle();
			subscription.Watch(command, (_, _) => ShowToggle());

			// A toggle button flips itself on a click, so the state of the command is written back once the click is done.
#if AVALONIACOMMANDS
			toggle.Click += (_, _) => Dispatcher.UIThread.Post(ShowToggle);
#else
			toggle.Click += (_, _) => toggle.Dispatcher.BeginInvoke(ShowToggle, DispatcherPriority.Background);
#endif

			return toggle;
		}

		var button = new Button { Command = command.Command, Content = content };

		SetTip(button, command);
		subscription.Watch(command, (_, _) => SetTip(button, command));

		return button;
	}

	private static void SetTip(Control control, SurfaceCommand command)
	{
		string shortcut = command.ShortcutText.Length > 0 ? $" ({command.ShortcutText})" : string.Empty;
		string tip = command.Title + shortcut;

#if AVALONIACOMMANDS
		ToolTip.SetTip(control, tip);
#else
		control.ToolTip = tip;
#endif
	}

	// The surface and its commands outlive a window, so every handler an emitted control registers on them goes through here, and a control that
	// leaves its window releases them all. Attaching again writes the control from the surface, because it missed the changes made while it was away.
	private sealed class SurfaceSubscription
	{
		private readonly CommandSurface _surface;
		private readonly Action<SurfaceSubscription> _fill;
		private readonly List<Action> _releases = [];

		private bool _isAttached;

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
