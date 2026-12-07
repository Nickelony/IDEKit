using Nickelony.Toolkit.AsyncCoordination.Callbacks;

namespace Nickelony.Toolkit.Commands.Surface;

/// <summary>
/// Builds the menus and the toolbars of a command catalog from the placements of its commands and keeps
/// their state current.
/// </summary>
/// <remarks>
/// <para>
/// The surface is a model with no UI framework: the WPF and Avalonia emitters turn it into controls.
/// It reads the runner's catalog, so a menu lists exactly what the runner runs. A menu or a toolbar lists its commands
/// by <see cref="CommandPlacement.Order"/>, lowest first, and the commands of the same order in the order the catalog names
/// them. A submenu and a top-level menu stand where the lowest order of the commands they hold puts them, and a tie keeps the
/// order in which the catalog first names them.
/// </para>
/// <para>
/// The surface refreshes the state of its commands when the runner raises
/// <see cref="CommandRunner.CommandStateChanged"/>, and rebuilds
/// when a <see cref="INotifyingCommandCatalog"/> raises <see cref="INotifyingCommandCatalog.CommandsChanged"/>.
/// A runner with a dispatcher keeps a UI-bound surface on its thread for both, because the surface
/// rebuilds there even when another thread changed the catalog. A runner without one leaves the surface on the thread
/// that raised the event.
/// </para>
/// <para>
/// A command that its context does not support (<see cref="SurfaceCommand.IsSupported"/>) stays
/// in the lists, with <see cref="SurfaceEntry.IsVisible"/> <see langword="false"/> for it, for the separator
/// before or after it that would be left at the start or the end of a group or twice in a row,
/// and for a submenu with nothing left to show. The surface decides that after every refresh and raises
/// <see cref="SurfaceEntry.VisibilityChanged"/> for each entry whose answer changed, so an emitter shows and hides
/// its controls with no rebuild.
/// </para>
/// <para>
/// The members that a host calls, <see cref="Refresh"/>, <see cref="Rebuild"/> and <see cref="CreateContextMenu"/>, take no lock,
/// because they write the lists that the emitters and the state notices read. A host calls them on the thread that runs the
/// handlers of the runner: the thread of its dispatcher, or, when the runner has none, one thread at a time. The surface does
/// no marshaling for them.
/// </para>
/// </remarks>
public sealed class CommandSurface : IDisposable
{
	private readonly CommandRunner _runner;
	private readonly CommandSurfaceHooks _hooks;
	private readonly Dictionary<string, List<SurfaceCommand>> _commandsById = new(StringComparer.Ordinal);
	private readonly List<SurfaceContextMenu> _contextMenus = [];

	private readonly Action<Exception>? _reportFault;

	private readonly object _updateGate = new();
	private int _updateDepth;
	private bool _isRebuildPending;
	private bool _isRebuildQueued;

	private bool _isDisposed;

	/// <param name="runner">The runner whose catalog the surface lists and whose state notices it follows.</param>
	/// <param name="hooks">The host's translation and shortcut hooks, or <see langword="null"/> for none.</param>
	/// <param name="reportFault">
	/// Receives the exception of a rebuild that a change of the catalog started and that threw, such as a hook, and the
	/// exception of a <see cref="Rebuilt"/> handler or a <see cref="SurfaceCommand.Changed"/> handler that threw, on the
	/// thread that raised it; <see langword="null"/> reports them nowhere.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="runner"/> is <see langword="null"/>.</exception>
	public CommandSurface(CommandRunner runner, CommandSurfaceHooks? hooks = null, Action<Exception>? reportFault = null)
	{
		ArgumentNullException.ThrowIfNull(runner);

		_runner = runner;
		_hooks = hooks ?? new CommandSurfaceHooks();
		_reportFault = reportFault;

		Build();

		_runner.CommandStateChanged += HandleCommandStateChanged;

		if (_runner.Catalog is INotifyingCommandCatalog catalog)
			catalog.CommandsChanged += HandleCommandsChanged;
	}

	/// <summary>
	/// Raised after <see cref="Rebuild"/> or a change of the catalog replaced <see cref="Menus"/>
	/// and <see cref="Toolbars"/>.
	/// </summary>
	/// <remarks>
	/// <para>
	/// An emitter that built controls from the previous lists builds them again.
	/// </para>
	/// <para>
	/// It is raised on the thread that called <see cref="Rebuild"/>, or for a change of the catalog on the thread of the
	/// dispatcher of the runner, or on the thread that changed the catalog when the runner has none. A handler that throws
	/// is contained and reported to <c>reportFault</c> of the constructor, so it reaches neither the caller of
	/// <see cref="Rebuild"/> nor the handlers after it.
	/// </para>
	/// </remarks>
	public event EventHandler? Rebuilt;

	/// <summary>
	/// The top-level menus, by the lowest <see cref="CommandPlacement.Order"/> of the commands they hold, and in the order the
	/// catalog first names them for the same order.
	/// </summary>
	public IReadOnlyList<SurfaceMenu> Menus { get; private set; } = [];

	/// <summary>The toolbars, in the order the catalog first names them.</summary>
	public IReadOnlyList<SurfaceToolbar> Toolbars { get; private set; } = [];

	/// <summary>
	/// Builds a context menu from the commands a host lists, with their current titles, shortcuts and states.
	/// </summary>
	/// <param name="entries">The commands, separators and submenus of the menu, in order.</param>
	/// <returns>
	/// The menu, which the surface keeps current until it is disposed. Dispose it when the menu closes.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="entries"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// An entry is <see langword="null"/>, or names a command the catalog lacks or one that needs arguments,
	/// because a menu item sends none.
	/// </exception>
	/// <remarks>
	/// <para>
	/// A separator that comes first, last or twice in a row is dropped, and so is a submenu with no entries left.
	/// The same holds inside a submenu. A host composes the list when the menu is requested, so a command it leaves
	/// out for the state it is in costs nothing.
	/// </para>
	/// <para>
	/// A command that the context does not support (<see cref="SurfaceCommand.IsSupported"/>) is listed
	/// with <see cref="SurfaceEntry.IsVisible"/> <see langword="false"/>, together with the separators and the submenus
	/// that it leaves with nothing to show.
	/// </para>
	/// <para>
	/// The host calls this method on the thread that runs handlers, the thread of the dispatcher
	/// of the runner or one thread at a time when the runner has none, because it adds the menu to the list
	/// that the state notices read.
	/// </para>
	/// </remarks>
	public SurfaceContextMenu CreateContextMenu(IReadOnlyList<ContextMenuEntry> entries)
	{
		ArgumentNullException.ThrowIfNull(entries);

		var commands = new List<SurfaceCommand>();
		IReadOnlyList<SurfaceEntry> built = CreateContextEntries(entries, commands);
		var menu = new SurfaceContextMenu(built, commands, release: ReleaseContextMenu);

		_contextMenus.Add(menu);
		UpdateVisibility();

		return menu;
	}

	/// <summary>
	/// Reads the title, the shortcut, the support, the availability and the checked state of every command again.
	/// </summary>
	/// <remarks>
	/// The host calls it when a rebound key or a language switch changes the text. A menu that is about to open
	/// calls it too, because the availability checks are polled and a host can change state without a notice. The host calls
	/// this method on the thread that runs handlers, the thread of the dispatcher of the runner or one thread at a time when
	/// the runner has none, because it writes the state that the emitters read.
	/// </remarks>
	public void Refresh()
	{
		foreach (List<SurfaceCommand> commands in _commandsById.Values)
		{
			foreach (SurfaceCommand command in commands)
				command.Refresh(_hooks);
		}

		foreach (SurfaceContextMenu menu in _contextMenus.ToArray())
		{
			foreach (SurfaceCommand command in menu.Commands)
				command.Refresh(_hooks);
		}

		UpdateVisibility();
	}

	/// <summary>
	/// Builds the menus and the toolbars again from the catalog, which also reads the menu headers
	/// through the hooks again.
	/// </summary>
	/// <remarks>
	/// The host calls this method on the thread that runs handlers, the thread of the dispatcher of the runner or one thread at a
	/// time when the runner has none, because it replaces the lists that the emitters read and raises <see cref="Rebuilt"/>
	/// on the calling thread.
	/// </remarks>
	public void Rebuild()
	{
		Build();
		RaiseRebuilt();
	}

	/// <summary>Stops following the runner and the catalog.</summary>
	public void Dispose()
	{
		if (_isDisposed)
			return;

		_isDisposed = true;
		_runner.CommandStateChanged -= HandleCommandStateChanged;

		if (_runner.Catalog is INotifyingCommandCatalog catalog)
			catalog.CommandsChanged -= HandleCommandsChanged;
	}

	private void HandleCommandStateChanged(object? sender, CommandStateChangedEventArgs e)
	{
		if (e.CommandId is null)
		{
			Refresh();
			return;
		}

		if (_commandsById.TryGetValue(e.CommandId, out List<SurfaceCommand>? commands))
		{
			foreach (SurfaceCommand command in commands)
				command.Refresh(_hooks);
		}

		foreach (SurfaceContextMenu menu in _contextMenus.ToArray())
		{
			foreach (SurfaceCommand command in menu.Commands.Where(command => command.CommandId == e.CommandId))
				command.Refresh(_hooks);
		}

		UpdateVisibility();
	}

	// Which entries show follows from the state of every command at once, so it is decided after the commands were read and not for one of them.
	private void UpdateVisibility()
	{
		var changes = new List<SurfaceEntry>();
		var toolbarChanges = new List<SurfaceToolbar>();

		SurfaceVisibility.Update(Menus, changes);

		foreach (SurfaceToolbar toolbar in Toolbars)
		{
			if (toolbar.SetVisible(SurfaceVisibility.Update(toolbar.Entries, changes)))
				toolbarChanges.Add(toolbar);
		}

		foreach (SurfaceContextMenu menu in _contextMenus)
			SurfaceVisibility.Update(menu.Entries, changes);

		foreach (SurfaceEntry entry in changes)
			entry.RaiseVisibilityChanged(ReportFault);

		foreach (SurfaceToolbar toolbar in toolbarChanges)
			toolbar.RaiseVisibilityChanged(ReportFault);
	}

	private void ReleaseContextMenu(SurfaceContextMenu menu) => _contextMenus.Remove(menu);

	// A separator that would come first, last or twice in a row is dropped, and a submenu left with nothing is dropped with its header.
	private List<SurfaceEntry> CreateContextEntries(IReadOnlyList<ContextMenuEntry> entries, List<SurfaceCommand> commands)
	{
		var built = new List<SurfaceEntry>(entries.Count);

		foreach (ContextMenuEntry entry in entries)
		{
			if (entry is null)
				throw new ArgumentException("The entries must not contain null.", nameof(entries));

			if (entry.CommandId is { } commandId)
			{
				built.Add(CreateContextCommand(commandId, commands));
			}
			else if (entry.Entries is { } children && entry.Title is { } title)
			{
				List<SurfaceEntry> submenu = CreateContextEntries(children, commands);

				if (submenu.Count > 0)
					built.Add(new SurfaceMenu(path: title, title, accessKey: entry.AccessKey, entries: submenu));
			}
			else if (built.Count > 0 && built[^1] is not SurfaceSeparator)
			{
				built.Add(new SurfaceSeparator());
			}
		}

		if (built.Count > 0 && built[^1] is SurfaceSeparator)
			built.RemoveAt(built.Count - 1);

		return built;
	}

	private SurfaceCommand CreateContextCommand(string commandId, List<SurfaceCommand> commands)
	{
		if (!_runner.Catalog.TryGetDescriptor(commandId, out CommandDescriptor? descriptor))
			throw new ArgumentException($"The catalog has no command '{commandId}', so a context menu cannot list it.");

		if (!descriptor.BindsWithoutArguments)
		{
			throw new ArgumentException(
				$"The command '{descriptor.Id}' needs arguments, and a menu item sends none, so a context menu cannot list it."
			);
		}

		var command = new SurfaceCommand(_runner, descriptor, ReportFault);

		command.Refresh(_hooks);
		commands.Add(command);

		return command;
	}

	/// <summary>
	/// Holds back the rebuilds that changes of the catalog ask for until the scope is disposed, which then rebuilds once.
	/// </summary>
	/// <returns>The scope. Disposing it ends the hold, and disposing it again does nothing.</returns>
	/// <remarks>
	/// A host that registers many commands in a row, such as the commands of a project that opens, wraps them in a scope so
	/// the menus and toolbars are built once and not for each registration. Scopes nest, and the rebuild comes when the
	/// outermost one ends. A rebuild that was queued before the scope opened waits for that end too, and one rebuild covers
	/// it and the changes made inside, so a scope that sees no change and holds back no queued rebuild rebuilds nothing.
	/// A runner with a dispatcher already joins the changes that come in one turn into one rebuild, which means that
	/// <see cref="Menus"/> and <see cref="Toolbars"/> still list the commands from before until that turn ended;
	/// <see cref="Rebuild"/> brings them up to date at once, on the thread that calls it.
	/// </remarks>
	public IDisposable BeginUpdate()
	{
		lock (_updateGate)
			_updateDepth++;

		return new UpdateScope(this);
	}

	// The catalog raises the event on whatever thread changed it, and the rebuild writes the lists that the emitters and the state notices read, so it
	// runs where those run: on the thread of the runner's dispatcher, or on the changing thread when the runner has none. The changes of one turn of that
	// thread are one rebuild, which reads the catalog as it is by then.
	private void HandleCommandsChanged(object? sender, CommandsChangedEventArgs e)
	{
		lock (_updateGate)
		{
			if (_updateDepth > 0)
			{
				_isRebuildPending = true;
				return;
			}

			if (_isRebuildQueued)
				return;

			_isRebuildQueued = true;
		}

		QueueRebuild();
	}

	private void EndUpdate()
	{
		lock (_updateGate)
		{
			if (--_updateDepth > 0 || !_isRebuildPending || _isRebuildQueued)
				return;

			_isRebuildPending = false;
			_isRebuildQueued = true;
		}

		QueueRebuild();
	}

	private void QueueRebuild()
	{
		try
		{
			_runner.PostToHandlerThread(() =>
			{
				lock (_updateGate)
				{
					_isRebuildQueued = false;

					// A rebuild that was queued before a scope opened waits for the end of the scope, which rebuilds once for it and for
					// the changes made inside; the rebuild that runs here covers every change so far, so none is left pending.
					if (_updateDepth > 0)
					{
						_isRebuildPending = true;
						return;
					}

					_isRebuildPending = false;
				}

				if (!_isDisposed)
					RebuildContained();
			});
		}
		catch (Exception exception) when (exception is OperationCanceledException or InvalidOperationException)
		{
			// A dispatcher that has shut down refuses the call, and then no surface is left to tell.
		}
	}

	private sealed class UpdateScope(CommandSurface surface) : IDisposable
	{
		private int _isDisposed;

		public void Dispose()
		{
			if (Interlocked.Exchange(ref _isDisposed, 1) == 0)
				surface.EndUpdate();
		}
	}

	// A hook that throws must not reach the thread that changed the catalog, so the fault goes to the host's report.
	private void RebuildContained()
	{
		try
		{
			Rebuild();
		}
		catch (Exception exception)
		{
			ReportFault(exception);
		}
	}

	// Each subscriber is contained on its own, so one that throws neither reaches the caller of the rebuild nor hides it from the next subscriber.
	private void RaiseRebuilt()
	{
		if (Rebuilt is not { } subscribers)
			return;

		foreach (Delegate subscriber in subscribers.GetInvocationList())
		{
			var handler = (EventHandler)subscriber;
			_ = CallbackContainment.TryRun(() => handler(this, EventArgs.Empty), ReportFault);
		}
	}

	private void ReportFault(Exception exception)
	{
		if (_reportFault is not { } reportFault)
			return;

		try
		{
			reportFault(exception);
		}
		catch (Exception)
		{
			// A reporter that throws has nowhere left to report to, and a fault of a subscriber must not reach the thread that raised the event.
		}
	}

	private void Build()
	{
		_commandsById.Clear();

		var menus = new MenuNode(path: string.Empty, name: string.Empty);
		var toolbars = new Dictionary<string, MenuNode>(StringComparer.Ordinal);

		List<MenuNode> toolbarOrder = [];

		// The nodes arrange what they collect by placement order, and the sequence number keeps the order of the catalog for the same order.
		var sequence = 0;

		foreach (CommandDescriptor descriptor in _runner.Catalog.Descriptors)
		{
			CommandPlacement? menuPlacement = descriptor.MenuPlacement;

			if (menuPlacement is not null)
			{
				MenuNode node = menus;
				string path = string.Empty;

				foreach (string name in menuPlacement.Container.Split('/'))
				{
					path = path.Length == 0 ? name : $"{path}/{name}";
					node = node.GetOrAddSubmenu(path, name);
				}

				node.Add(menuPlacement, sequence++, Create(descriptor, menuPlacement));
			}

			CommandPlacement? toolbarPlacement = descriptor.ToolbarPlacement;

			if (toolbarPlacement is not null)
			{
				if (!toolbars.TryGetValue(toolbarPlacement.Container, out MenuNode? toolbar))
				{
					toolbar = new MenuNode(toolbarPlacement.Container, toolbarPlacement.Container);
					toolbars[toolbarPlacement.Container] = toolbar;
					toolbarOrder.Add(toolbar);
				}

				toolbar.Add(toolbarPlacement, sequence++, Create(descriptor, toolbarPlacement));
			}
		}

		// A separator that a top-level menu would begin has no place in the menu bar, so only the menus are kept.
		Menus = [.. menus.ToEntries(_hooks).OfType<SurfaceMenu>()];
		Toolbars = [.. toolbarOrder.Select(toolbar => new SurfaceToolbar(toolbar.Name, toolbar.ToEntries(_hooks)))];

		UpdateVisibility();
	}

	private SurfaceCommand Create(CommandDescriptor descriptor, CommandPlacement placement)
	{
		var command = new SurfaceCommand(_runner, descriptor, ReportFault, placement);

		if (!_commandsById.TryGetValue(descriptor.Id, out List<SurfaceCommand>? commands))
		{
			commands = [];
			_commandsById[descriptor.Id] = commands;
		}

		commands.Add(command);
		command.Refresh(_hooks);

		return command;
	}

	// A menu is collected as a tree of nodes while the catalog is read, and turned into the immutable entries once the tree is complete.
	private sealed class MenuNode(string path, string name) : MenuItem
	{
		private readonly Dictionary<string, MenuNode> _submenus = new(StringComparer.Ordinal);

		private readonly List<MenuItem> _items = [];

		internal string Name { get; } = name;

		// A submenu stands where its lowest order puts it, and among the same order where its first command stands in the catalog.
		internal override int Order => _items.Min(item => item.Order);
		internal override int Sequence => _items.Min(item => item.Sequence);

		// The separator comes before a submenu whose first command asks for one, and only that command: a nested submenu that begins a
		// group has its separator in this one, and it does not travel further up.
		internal override bool BeginsGroup => Arrange().FirstOrDefault() is PlacedEntry { BeginsGroup: true };

		internal MenuNode GetOrAddSubmenu(string submenuPath, string submenuName)
		{
			if (_submenus.TryGetValue(submenuPath, out MenuNode? existing))
				return existing;

			var node = new MenuNode(submenuPath, submenuName);

			_submenus[submenuPath] = node;
			_items.Add(node);

			return node;
		}

		internal void Add(CommandPlacement placement, int sequence, SurfaceEntry entry) => _items.Add(new PlacedEntry(placement, sequence, entry));

		internal List<SurfaceEntry> ToEntries(CommandSurfaceHooks hooks)
		{
			var entries = new List<SurfaceEntry>();

			foreach (MenuItem item in Arrange())
			{
				if (item.BeginsGroup && entries.Count > 0)
					entries.Add(new SurfaceSeparator());

				entries.Add(item is MenuNode node ? node.ToMenu(hooks) : ((PlacedEntry)item).Entry);
			}

			return entries;
		}

		private IEnumerable<MenuItem> Arrange() => _items.OrderBy(item => item.Order).ThenBy(item => item.Sequence);

		private SurfaceMenu ToMenu(CommandSurfaceHooks hooks)
		{
			string title = hooks.GetMenuTitle?.Invoke(path) is { Length: > 0 } translated ? translated : Name;
			return new SurfaceMenu(path, title, accessKey: hooks.GetMenuAccessKey?.Invoke(path), entries: ToEntries(hooks));
		}
	}

	// What a node holds: a command with its placement, or a submenu.
	private abstract class MenuItem
	{
		internal abstract int Order { get; }
		internal abstract int Sequence { get; }
		internal abstract bool BeginsGroup { get; }
	}

	private sealed class PlacedEntry(CommandPlacement placement, int sequence, SurfaceEntry entry) : MenuItem
	{
		internal override int Order => placement.Order;
		internal override int Sequence { get; } = sequence;
		internal override bool BeginsGroup => placement.BeginsGroup;
		internal SurfaceEntry Entry { get; } = entry;
	}
}
