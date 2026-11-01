using Nickelony.Toolkit.Commands;

namespace Nickelony.Toolkit.QuickPick.Commands;

/// <summary>Lists the commands of a catalog as the command mode of a quick pick, and runs the one the user accepts.</summary>
/// <remarks>
/// <para>
/// The provider lists a command only when a person can run it from the palette: a request without arguments must bind
/// (<see cref="CommandDescriptor.RunsWithoutArguments"/>), so a command that needs arguments stays out until a preset gives it some. Commands
/// of kind <see cref="CommandKind.Query"/> stay out unless <see cref="CommandQuickPickOptions.IncludeQueries"/> is set. A command of kind
/// <see cref="CommandKind.Interactive"/> is listed, because a person is present.
/// </para>
/// <para>
/// The items are read from the catalog, the title delegate and the shortcut delegate on every listing, so a catalog that changes, a language
/// switch and a rebound key show up the next time the palette lists. The items come ordered by title, and the filter mode keeps that order,
/// so the recently run commands come first and the others follow by title. Accepting an item starts the command through
/// <see cref="CommandRunner.Run"/>, and the session of the palette has ended by then; a command that fails or is unavailable
/// reports it through <see cref="CommandRunner.Ran"/>, which is where the host learns of it.
/// </para>
/// </remarks>
public sealed class CommandQuickPickProvider : IQuickPickProvider
{
	private readonly ICommandCatalog _catalog;
	private readonly CommandRunner _runner;
	private readonly Func<CommandDescriptor, string>? _getTitle;
	private readonly Func<string, string?>? _getShortcutText;
	private readonly Func<CommandDescriptor, bool>? _isEnabled;
	private readonly CommandQuickPickOptions _options;
	private readonly QuickPickGroup _otherGroup;

	/// <param name="catalog">The commands to list. The provider reads <see cref="ICommandCatalog.Descriptors"/> on every listing.</param>
	/// <param name="runner">Runs the command the user accepts. It should run the same catalog.</param>
	/// <param name="getTitle">
	/// Gets the text a command shows as its label, or <see langword="null"/> to show the <see cref="CommandDescriptor.Title"/> and, without one,
	/// the <see cref="CommandDescriptor.Id"/>. A host that translates its titles passes its lookup here. A delegate that returns a null or
	/// whitespace-only text shows the id. It runs once per listed command on every listing, on the dispatcher thread of the controller.
	/// </param>
	/// <param name="getShortcutText">
	/// Gets the shortcut of a command by its id as display text, or <see langword="null"/> to show none. A delegate that returns
	/// <see langword="null"/> or an empty text shows none for that command. It runs once per listed command on every listing, on the
	/// dispatcher thread of the controller.
	/// </param>
	/// <param name="isEnabled">
	/// Tells whether a command applies to the current state of the host, or <see langword="null"/> to enable every listed command. The palette
	/// lists a command that answers <see langword="false"/> dimmed and never accepts it. It runs once per listed command on every listing, on the
	/// dispatcher thread of the controller.
	/// </param>
	/// <param name="options">The choices of the provider, or <see langword="null"/> for <see cref="CommandQuickPickOptions.Default"/>.</param>
	/// <exception cref="ArgumentNullException"><paramref name="catalog"/> or <paramref name="runner"/> is <see langword="null"/>.</exception>
	public CommandQuickPickProvider(
		ICommandCatalog catalog,
		CommandRunner runner,
		Func<CommandDescriptor, string>? getTitle = null,
		Func<string, string?>? getShortcutText = null,
		Func<CommandDescriptor, bool>? isEnabled = null,
		CommandQuickPickOptions? options = null
	)
	{
		ArgumentNullException.ThrowIfNull(catalog);
		ArgumentNullException.ThrowIfNull(runner);

		_catalog = catalog;
		_runner = runner;
		_getTitle = getTitle;
		_getShortcutText = getShortcutText;
		_isEnabled = isEnabled;
		_options = options ?? CommandQuickPickOptions.Default;
		_otherGroup = new QuickPickGroup("other", _options.OtherGroupLabel);
		RecentGroup = new QuickPickGroup("recent", _options.RecentGroupLabel);
	}

	/// <summary>The text that picks the command mode; <c>&gt;</c>, as in the command palette of VS Code.</summary>
	public string Prefix => ">";

	/// <inheritdoc/>
	public string Name => _options.Name;

	/// <inheritdoc/>
	public string Placeholder => _options.Placeholder;

	/// <inheritdoc/>
	public QuickPickFilterMode FilterMode => QuickPickFilterMode.Words;

	/// <inheritdoc/>
	public string EmptyText => _options.EmptyText;

	/// <inheritdoc/>
	public QuickPickGroup? RecentGroup { get; }

	/// <inheritdoc/>
	public Task<IReadOnlyList<QuickPickItem>> GetItemsAsync(QuickPickRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		// The delegates run here and not after an await, so they run on the thread the controller starts a query on.
		IReadOnlyList<CommandDescriptor> descriptors = _catalog.Descriptors;
		List<QuickPickItem> items = new(descriptors.Count);

		foreach (CommandDescriptor descriptor in descriptors)
		{
			if (descriptor.RunsWithoutArguments && (_options.IncludeQueries || descriptor.Kind != CommandKind.Query))
				items.Add(CreateItem(descriptor));
		}

		items.Sort(static (left, right) =>
		{
			int byLabel = StringComparer.OrdinalIgnoreCase.Compare(left.Label, right.Label);

			return byLabel != 0 ? byLabel : StringComparer.Ordinal.Compare(left.Key, right.Key);
		});

		return Task.FromResult<IReadOnlyList<QuickPickItem>>(items);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The task completes once the command has started and not once it has ended, because a command of kind
	/// <see cref="CommandKind.Interactive"/> can wait for a person, and the controller accepts nothing until the task completes.
	/// </remarks>
	public Task AcceptAsync(QuickPickAcceptRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		_runner.Run(new CommandRunRequest(request.Item.Key));

		return Task.CompletedTask;
	}

	private QuickPickItem CreateItem(CommandDescriptor descriptor)
	{
		string title = _getTitle is null ? descriptor.Title ?? descriptor.Id : _getTitle(descriptor);
		string? shortcut = _getShortcutText?.Invoke(descriptor.Id);

		return new QuickPickItem(descriptor.Id, string.IsNullOrWhiteSpace(title) ? descriptor.Id : title)
		{
			Description = descriptor.Category,
			IconKey = descriptor.Category,
			TrailingText = string.IsNullOrEmpty(shortcut) ? null : shortcut,
			IsEnabled = _isEnabled is null || _isEnabled(descriptor),
			Group = _otherGroup,
		};
	}
}
