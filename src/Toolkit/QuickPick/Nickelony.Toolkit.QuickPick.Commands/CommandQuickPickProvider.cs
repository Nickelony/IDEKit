using System.Globalization;
using Nickelony.Toolkit.Commands;

namespace Nickelony.Toolkit.QuickPick.Commands;

/// <summary>Lists the commands of the catalog of a runner as the command mode of a quick pick, and runs the one the user accepts.</summary>
/// <remarks>
/// <para>
/// The provider lists a command only when a person can run it from the palette: a request without arguments
/// must bind (<see cref="CommandDescriptor.RunsWithoutArguments"/>), so a command that needs arguments stays out until a preset
/// gives it some. Commands of kind <see cref="CommandKind.Query"/> stay out unless <see cref="CommandQuickPickOptions.IncludeQueries"/> is set.
/// A command of kind <see cref="CommandKind.Interactive"/> is listed, because a person is present. A command whose availability check names a reason
/// is listed dimmed, with the reason as the detail line, and cannot be accepted.
/// </para>
/// <para>
/// The items are read from the catalog of the runner, the availability checks and the hooks on every listing, so a catalog that changes,
/// a language switch and a rebound key show up the next time the palette lists. The items come ordered by title in the current UI culture,
/// and the filter mode keeps that order, so the recently run commands come first and the others follow by title. Accepting an item starts
/// the command through <see cref="CommandRunner.Start"/>, and the session of the palette has ended by then; a command that fails or is unavailable
/// reports it through <see cref="CommandRunner.Ran"/>, which is where the host learns of it. A host that wants a narrower palette than its keys gives
/// the provider a second runner over a narrower catalog.
/// </para>
/// </remarks>
public sealed class CommandQuickPickProvider : IQuickPickProvider
{
	private readonly CommandRunner _runner;
	private readonly CommandQuickPickHooks _hooks;
	private readonly CommandQuickPickOptions _options;
	private readonly QuickPickGroup _otherGroup;

	/// <param name="runner">
	/// Runs the command the user accepts. The provider lists the <see cref="CommandRunner.Catalog"/> of the runner and reads
	/// its <see cref="ICommandCatalog.Descriptors"/> on every listing, so it lists exactly what the runner runs.
	/// </param>
	/// <param name="hooks">The translations and the shortcut text of the host, or <see langword="null"/> to show the text of the descriptors.</param>
	/// <param name="options">The choices of the provider, or <see langword="null"/> for <see cref="CommandQuickPickOptions.Default"/>.</param>
	/// <exception cref="ArgumentNullException"><paramref name="runner"/> is <see langword="null"/>.</exception>
	public CommandQuickPickProvider(CommandRunner runner, CommandQuickPickHooks? hooks = null, CommandQuickPickOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(runner);

		_runner = runner;
		_hooks = hooks ?? new CommandQuickPickHooks();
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

		// The hooks and the checks run here and not after an await, so they run on the thread the controller starts a query on.
		IReadOnlyList<CommandDescriptor> descriptors = _runner.Catalog.Descriptors;
		List<QuickPickItem> items = new(descriptors.Count);

		foreach (CommandDescriptor descriptor in descriptors)
		{
			if (descriptor.RunsWithoutArguments && (_options.IncludeQueries || descriptor.Kind != CommandKind.Query))
				items.Add(CreateItem(descriptor));
		}

		var byLabel = StringComparer.Create(CultureInfo.CurrentUICulture, ignoreCase: true);

		items.Sort(
			(left, right) =>
			{
				int labels = byLabel.Compare(left.Label, right.Label);
				return labels != 0 ? labels : StringComparer.Ordinal.Compare(left.Key, right.Key);
			}
		);

		return Task.FromResult<IReadOnlyList<QuickPickItem>>(items);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The task completes once the command has started and not once it has ended, because a command of kind <see cref="CommandKind.Interactive"/>
	/// can wait for a person, and the controller accepts nothing until the task completes.
	/// </remarks>
	public Task AcceptAsync(QuickPickAcceptRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		_runner.Start(new CommandRunRequest(request.Item.Key));

		return Task.CompletedTask;
	}

	private static string? FirstText(string? preferred, string? fallback) => string.IsNullOrWhiteSpace(preferred) ? fallback : preferred;

	private static string? FindUnavailableReason(CommandDescriptor descriptor)
	{
		try
		{
			return descriptor.GetUnavailableReason();
		}
		catch (Exception)
		{
			// The command stays enabled, so accepting it runs it and the run reports the fault of the check through Ran.
			return null;
		}
	}

	private QuickPickItem CreateItem(CommandDescriptor descriptor)
	{
		string title = FirstText(_hooks.GetTitle?.Invoke(descriptor), FirstText(descriptor.Title, descriptor.Id))!;

		string? shortcut = _hooks.GetShortcutText?.Invoke(descriptor);
		string? unavailable = FindUnavailableReason(descriptor);

		return new QuickPickItem(descriptor.Id, title)
		{
			Description = FirstText(_hooks.GetCategory?.Invoke(descriptor), descriptor.Category),
			Detail = unavailable,
			IconKey = descriptor.Category,
			TrailingText = string.IsNullOrEmpty(shortcut) ? null : shortcut,
			IsEnabled = unavailable is null,
			Group = _otherGroup,
		};
	}
}
