using Avalonia.Controls;

namespace Nickelony.Toolkit.Commands.Surface.Avalonia;

/// <summary>
/// Writes the menus of a <see cref="CommandSurface"/> into a <see cref="NativeMenu"/>, the menu bar of macOS
/// and the global menu of a Linux desktop.
/// </summary>
/// <remarks>
/// <para>
/// The host owns the <see cref="NativeMenu"/> and assigns it with <c>NativeMenu.SetMenu</c>,
/// because macOS refuses a second native menu for one window: the emitter fills the menu
/// it is given and, after <see cref="CommandSurface.Rebuilt"/>, writes it again into the same object. An item runs
/// the <see cref="SurfaceCommand.Command"/> of its command and follows its text, availability and check mark.
/// </para>
/// <para>
/// A native item has no access key: the text is the plain title, with each underscore doubled because the platform
/// reads a lone one as a mark. The menu refreshes the surface each time the platform is about to show it.
/// </para>
/// <para>
/// An item shows or hides with <see cref="SurfaceEntry.IsVisible"/>, so a command that the context does not support,
/// and the submenu that would be left with nothing, is hidden from the native menu and shown again with no rebuild.
/// A separator takes the other route: no platform backend is known to hide a native separator, so one that is not shown
/// is taken out of its menu and put back, which every backend honors.
/// </para>
/// </remarks>
public static class NativeMenuEmitter
{
	/// <summary>
	/// Writes the menus of a surface into a native menu and keeps them current until the subscription is disposed.
	/// </summary>
	/// <param name="menu">The native menu to write into. The call clears its items.</param>
	/// <param name="surface">The surface whose menus the native menu lists.</param>
	/// <param name="hooks">
	/// The gesture and icon choices, or <see langword="null"/> for none.
	/// </param>
	/// <returns>
	/// The subscription, which stops the native menu from following the surface when disposed. The items stay
	/// as they are.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="menu"/> or <paramref name="surface"/> is <see langword="null"/>.
	/// </exception>
	public static IDisposable Attach(NativeMenu menu, CommandSurface surface, NativeMenuHooks? hooks = null)
	{
		ArgumentNullException.ThrowIfNull(menu);
		ArgumentNullException.ThrowIfNull(surface);

		var subscription = new NativeSubscription(menu, surface, hooks ?? new NativeMenuHooks());

		subscription.Fill();

		return subscription;
	}

	// The platform draws no access key, and a lone underscore would be read as the mark of one, so every underscore is doubled to be shown.
	internal static string GetNativeText(string title) => title.Replace("_", "__", StringComparison.Ordinal);

	private sealed class NativeSubscription : IDisposable
	{
		private readonly NativeMenu _menu;
		private readonly CommandSurface _surface;
		private readonly NativeMenuHooks _hooks;
		private readonly List<Action> _releases = [];

		private bool _isDisposed;

		internal NativeSubscription(NativeMenu menu, CommandSurface surface, NativeMenuHooks hooks)
		{
			_menu = menu;
			_surface = surface;
			_hooks = hooks;

			_surface.Rebuilt += HandleRebuilt;
			_menu.NeedsUpdate += HandleNeedsUpdate;
		}

		public void Dispose()
		{
			if (_isDisposed)
				return;

			_isDisposed = true;

			_surface.Rebuilt -= HandleRebuilt;
			_menu.NeedsUpdate -= HandleNeedsUpdate;

			ReleaseCommands();
		}

		internal void Fill()
		{
			ReleaseCommands();
			_menu.Items.Clear();

			foreach (SurfaceMenu surfaceMenu in _surface.Menus)
				_menu.Items.Add(CreateMenuItem(surfaceMenu));
		}

		private void HandleRebuilt(object? sender, EventArgs e) => Fill();

		// The platform asks right before it shows a menu, so state the host changed without a notice is read now.
		private void HandleNeedsUpdate(object? sender, EventArgs e) => _surface.Refresh();

		private void ReleaseCommands()
		{
			foreach (Action release in _releases)
				release();

			_releases.Clear();
		}

		private NativeMenuItem CreateMenuItem(SurfaceMenu surfaceMenu)
		{
			var submenu = new NativeMenu();
			var slots = new List<(SurfaceEntry Entry, NativeMenuItemBase Item)>();

			foreach (SurfaceEntry entry in surfaceMenu.Entries)
			{
				NativeMenuItemBase item = CreateEntry(entry);

				slots.Add((entry, item));

				if (item is NativeMenuItemSeparator)
					Watch(entry, () => Layout(submenu, slots));
			}

			Layout(submenu, slots);

			return ShowOrHide(new NativeMenuItem(GetNativeText(surfaceMenu.Title)) { Menu = submenu }, surfaceMenu);
		}

		// Taking a hidden separator out is the portable choice: how each platform backend treats a separator that is merely invisible is not
		// known, so the menu holds the separators that show and none of the others.
		private static void Layout(NativeMenu menu, List<(SurfaceEntry Entry, NativeMenuItemBase Item)> slots)
		{
			List<NativeMenuItemBase> wanted =
			[
				.. slots.Where(slot => slot.Item is not NativeMenuItemSeparator || slot.Entry.IsVisible).Select(slot => slot.Item),
			];

			if (menu.Items.SequenceEqual(wanted))
				return;

			menu.Items.Clear();

			foreach (NativeMenuItemBase item in wanted)
				menu.Items.Add(item);
		}

		private void Watch(SurfaceEntry entry, Action apply)
		{
			EventHandler handler = (_, _) => apply();
			entry.VisibilityChanged += handler;
			_releases.Add(() => entry.VisibilityChanged -= handler);
		}

		private NativeMenuItem CreateEntry(SurfaceEntry entry)
		{
			return entry switch
			{
				SurfaceMenu submenu => CreateMenuItem(submenu),
				SurfaceCommand command => CreateCommandItem(command),
				SurfaceSeparator => new NativeMenuItemSeparator(),
				_ => throw new InvalidOperationException("The surface holds an entry of an unknown kind."),
			};
		}

		private NativeMenuItem CreateCommandItem(SurfaceCommand command)
		{
			var item = new NativeMenuItem { Command = command.Command };

			if (command.IsCheckable)
				item.ToggleType = MenuItemToggleType.CheckBox;

			if (command.IconKey is { } iconKey)
				item.Icon = _hooks.CreateIcon?.Invoke(iconKey);

			void SetItemState()
			{
				item.Header = GetNativeText(command.Title);
				item.IsEnabled = command.IsEnabled;
				item.IsChecked = command.IsChecked;
				item.ToolTip = command.IsEnabled ? null : command.UnavailableReason;
				item.Gesture = _hooks.GetGesture?.Invoke(command.CommandId);
			}

			SetItemState();

			EventHandler handler = (_, _) => SetItemState();
			command.Changed += handler;
			_releases.Add(() => command.Changed -= handler);

			return ShowOrHide(item, command);
		}

		private NativeMenuItem ShowOrHide(NativeMenuItem item, SurfaceEntry entry)
		{
			item.IsVisible = entry.IsVisible;
			Watch(entry, () => item.IsVisible = entry.IsVisible);

			return item;
		}
	}
}
